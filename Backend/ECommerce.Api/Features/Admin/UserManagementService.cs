using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Auth;
using ECommerce.Api.Features.Notifications;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Features.Admin;

public sealed record AdminUserResponse(
    Guid Id,
    string DisplayName,
    string Email,
    string Role,
    IReadOnlyList<string> Roles,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    int OrderCount,
    bool InvitationPending);

/// <param name="IsAssignable">True for staff roles: the only roles an admin can create users with or switch staff to.</param>
public sealed record RoleResponse(Guid Id, string Name, int UserCount, bool IsAssignable);

public sealed record CreateUserRequest
{
    [Required(ErrorMessage = "Display name is required.")]
    [StringLength(60, MinimumLength = 2, ErrorMessage = "Display name must be between 2 and 60 characters.")]
    public string DisplayName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email is required.")]
    [StringLength(256, ErrorMessage = "Email must be 256 characters or fewer.")]
    [RegularExpression(ValidationRules.EmailPattern, ErrorMessage = "Enter a valid email address, e.g. name@example.com.")]
    public string Email { get; set; } = string.Empty;

    // Passwords are compared exactly as typed, so they skip the global trimming converter.
    [JsonConverter(typeof(RawStringConverter))]
    [Required(ErrorMessage = "Password is required.")]
    [StringLength(100, MinimumLength = ValidationRules.PasswordMinLength, ErrorMessage = "Password must be between 8 and 100 characters.")]
    public string Password { get; set; } = string.Empty;

    // Checked against the AspNetRoles table, and must be a staff role (Admin or Editor):
    // customers create their own accounts through public registration.
    [Required(ErrorMessage = "Role is required.")]
    [StringLength(64)]
    public string Role { get; set; } = AppRoles.Editor;
}

public sealed record UpdateUserRequest
{
    [Required(ErrorMessage = "Display name is required.")]
    [StringLength(60, MinimumLength = 2, ErrorMessage = "Display name must be between 2 and 60 characters.")]
    public string DisplayName { get; set; } = string.Empty;

    // No Email here: an account's email (also its sign-in name) can't be changed after it is created.
}

public sealed record UpdateUserRoleRequest
{
    [Required(ErrorMessage = "Role is required.")]
    [StringLength(64)]
    public string Role { get; set; } = AppRoles.Editor;
}

public sealed record UpdateUserStatusRequest(bool IsActive);

public interface IUserManagementService
{
    Task<IReadOnlyList<AdminUserResponse>> ListAsync(string? search, string? role);
    Task<AdminUserResponse?> GetAsync(Guid id);
    /// <summary>Creates a staff account with a temporary password and emails the user an invitation.</summary>
    Task<AdminUserResponse> CreateAsync(Guid currentUserId, CreateUserRequest request);

    /// <summary>Emails a fresh invitation link to a staff user who hasn't set their password yet. Older links stop working.</summary>
    Task<AdminUserResponse> ResendInvitationAsync(Guid currentUserId, Guid id);

    Task<AdminUserResponse> UpdateDetailsAsync(Guid id, UpdateUserRequest request);
    Task<AdminUserResponse> ChangeRoleAsync(Guid currentUserId, Guid id, string role);
    Task<AdminUserResponse> SetActiveAsync(Guid currentUserId, Guid id, bool isActive);
    Task<IReadOnlyList<RoleResponse>> GetRolesAsync();
}

public sealed class UserManagementService(
    ECommerceDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    INotificationEmails notificationEmails) : IUserManagementService
{
    public async Task<IReadOnlyList<AdminUserResponse>> ListAsync(string? search, string? role)
    {
        var users = dbContext.Users.AsNoTracking();

        var term = TextNormalizer.TrimToNull(search);
        if (term is not null)
        {
            var pattern = $"%{term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            users = users.Where(user => EF.Functions.Like(user.DisplayName, pattern, "\\") || EF.Functions.Like(user.Email!, pattern, "\\"));
        }

        var roleName = TextNormalizer.TrimToNull(role);
        if (roleName is not null)
        {
            // Users -> AspNetUserRoles -> AspNetRoles: the many-to-many join Identity maintains.
            users = users.Where(user => dbContext.UserRoles.Any(link => link.UserId == user.Id
                && dbContext.Roles.Any(r => r.Id == link.RoleId && r.Name == roleName)));
        }

        var rows = await Project(users.OrderBy(user => user.DisplayName).ThenBy(user => user.Email)).ToListAsync();
        return rows.Select(ToResponse).ToList();
    }

    public async Task<AdminUserResponse?> GetAsync(Guid id)
    {
        var row = await Project(dbContext.Users.AsNoTracking().Where(user => user.Id == id)).SingleOrDefaultAsync();
        return row is null ? null : ToResponse(row);
    }

    public async Task<AdminUserResponse> CreateAsync(Guid currentUserId, CreateUserRequest request)
    {
        var role = await FindStaffRoleAsync(request.Role);
        var email = request.Email.Trim();

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            throw new RequestValidationException(nameof(CreateUserRequest.Email), "An account with this email already exists.");
        }

        var user = new ApplicationUser
        {
            DisplayName = request.DisplayName.Trim(),
            Email = email,
            UserName = email,
            // The admin chose this password, so the user must replace it before using the dashboard.
            MustChangePassword = true,
        };

        // User, role link and invitation email are saved together: no invitation for an account that wasn't created.
        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        var creation = await userManager.CreateAsync(user, request.Password);
        if (!creation.Succeeded)
        {
            throw new RequestValidationException(IdentityErrorMapper.ToFieldErrors(creation.Errors));
        }

        EnsureSucceeded(await userManager.AddToRoleAsync(user, role.Name!));
        await QueueInvitationAsync(user, role.Name!, currentUserId);
        await transaction.CommitAsync();

        return (await GetAsync(user.Id))!;
    }

    public async Task<AdminUserResponse> ResendInvitationAsync(Guid currentUserId, Guid id)
    {
        var user = await FindUserAsync(id);
        if (!user.MustChangePassword)
        {
            throw new BusinessRuleException("This user has already set their password, so there's no invitation to resend.");
        }

        if (!user.IsActive)
        {
            throw new BusinessRuleException("Reactivate this user before sending a new invitation.");
        }

        var role = (await userManager.GetRolesAsync(user)).FirstOrDefault(AppRoles.IsStaff)
            ?? throw new BusinessRuleException("Only staff accounts receive invitations.");

        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        // A new stamp invalidates every earlier invitation link, so only the newest email works.
        EnsureSucceeded(await userManager.UpdateSecurityStampAsync(user));
        await QueueInvitationAsync(user, role, currentUserId);
        await transaction.CommitAsync();

        return (await GetAsync(id))!;
    }

    public async Task<AdminUserResponse> UpdateDetailsAsync(Guid id, UpdateUserRequest request)
    {
        var user = await FindUserAsync(id);
        user.DisplayName = request.DisplayName.Trim();
        EnsureSucceeded(await userManager.UpdateAsync(user));

        return (await GetAsync(id))!;
    }

    public async Task<AdminUserResponse> ChangeRoleAsync(Guid currentUserId, Guid id, string roleName)
    {
        var role = await FindStaffRoleAsync(roleName);
        var user = await FindUserAsync(id);

        if (id == currentUserId)
        {
            throw new BusinessRuleException("You can't change your own role. Ask another admin to do it.");
        }

        var currentRoles = await userManager.GetRolesAsync(user);
        if (currentRoles.Count == 1 && currentRoles[0] == role.Name)
        {
            return (await GetAsync(id))!;
        }

        // Staff (Admin/Editor) and customers are separate kinds of account: a shopper's account, cart and
        // orders never become a back-office login, and staff are never turned into shoppers.
        if (!currentRoles.Any(AppRoles.IsStaff))
        {
            throw new BusinessRuleException("Only staff roles can be changed. Customer accounts can't be turned into admin or editor accounts.");
        }

        if (currentRoles.Contains(AppRoles.Admin) && role.Name != AppRoles.Admin && user.IsActive)
        {
            await EnsureAnotherActiveAdminExistsAsync(id);
        }

        // The UI uses one role per user: replace the user's role links in one transaction.
        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        if (currentRoles.Count > 0)
        {
            EnsureSucceeded(await userManager.RemoveFromRolesAsync(user, currentRoles));
        }

        EnsureSucceeded(await userManager.AddToRoleAsync(user, role.Name!));
        // New stamp = the user's current token is rejected, so the new role applies immediately.
        EnsureSucceeded(await userManager.UpdateSecurityStampAsync(user));
        await transaction.CommitAsync();

        return (await GetAsync(id))!;
    }

    public async Task<AdminUserResponse> SetActiveAsync(Guid currentUserId, Guid id, bool isActive)
    {
        var user = await FindUserAsync(id);

        if (id == currentUserId)
        {
            throw new BusinessRuleException("You can't deactivate or reactivate your own account.");
        }

        if (user.IsActive == isActive)
        {
            return (await GetAsync(id))!;
        }

        if (!isActive && await userManager.IsInRoleAsync(user, AppRoles.Admin))
        {
            await EnsureAnotherActiveAdminExistsAsync(id);
        }

        user.IsActive = isActive;
        // Saves IsActive and issues a new security stamp, which signs a deactivated user out everywhere.
        EnsureSucceeded(await userManager.UpdateSecurityStampAsync(user));

        return (await GetAsync(id))!;
    }

    public async Task<IReadOnlyList<RoleResponse>> GetRolesAsync()
    {
        return await dbContext.Roles
            .AsNoTracking()
            .OrderBy(role => role.Name)
            .Select(role => new RoleResponse(
                role.Id,
                role.Name!,
                dbContext.UserRoles.Count(link => link.RoleId == role.Id),
                role.Name == AppRoles.Admin || role.Name == AppRoles.Editor))
            .ToListAsync();
    }

    private sealed record UserRow(ApplicationUser User, List<string> Roles, int OrderCount);

    // One SQL query for users + their role names + order counts (no N+1).
    private IQueryable<UserRow> Project(IQueryable<ApplicationUser> users) =>
        users.Select(user => new UserRow(
            user,
            dbContext.UserRoles
                .Where(link => link.UserId == user.Id)
                .Join(dbContext.Roles, link => link.RoleId, role => role.Id, (link, role) => role.Name!)
                .ToList(),
            dbContext.Orders.Count(order => order.UserId == user.Id)));

    private static AdminUserResponse ToResponse(UserRow row)
    {
        var primaryRole = AppRoles.All.FirstOrDefault(row.Roles.Contains) ?? row.Roles.FirstOrDefault() ?? "None";
        return new AdminUserResponse(
            row.User.Id,
            row.User.DisplayName,
            row.User.Email ?? string.Empty,
            primaryRole,
            row.Roles.Order().ToList(),
            row.User.IsActive,
            row.User.CreatedAtUtc,
            row.OrderCount,
            row.User.MustChangePassword);
    }

    private async Task<IdentityRole<Guid>> FindRoleAsync(string roleName) =>
        await roleManager.FindByNameAsync(roleName.Trim())
            ?? throw new RequestValidationException("Role", $"'{roleName}' is not a valid role.");

    /// <summary>Admins can only assign Admin or Editor. Customers sign up themselves through registration.</summary>
    private async Task<IdentityRole<Guid>> FindStaffRoleAsync(string roleName)
    {
        var role = await FindRoleAsync(roleName);
        if (!AppRoles.IsStaff(role.Name))
        {
            throw new RequestValidationException("Role", "Choose Admin or Editor. Customers create their own accounts by registering on the store.");
        }

        return role;
    }

    private async Task<ApplicationUser> FindUserAsync(Guid id) =>
        await userManager.FindByIdAsync(id.ToString()) ?? throw new NotFoundException("User not found.");

    // Must run inside the caller's transaction (the outbox rule). The token is generated after every change that
    // touches the SecurityStamp, because a stamp change would make it invalid.
    private async Task QueueInvitationAsync(ApplicationUser user, string role, Guid invitedByUserId)
    {
        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        await notificationEmails.QueueStaffInvitationAsync(user.Id, role, token, invitedByUserId);
    }

    private async Task EnsureAnotherActiveAdminExistsAsync(Guid excludedUserId)
    {
        var otherActiveAdmins = (await userManager.GetUsersInRoleAsync(AppRoles.Admin))
            .Count(admin => admin.Id != excludedUserId && admin.IsActive);
        if (otherActiveAdmins == 0)
        {
            throw new BusinessRuleException("This is the last active admin. Make another user an admin first.");
        }
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new RequestValidationException(IdentityErrorMapper.ToFieldErrors(result.Errors));
        }
    }
}
