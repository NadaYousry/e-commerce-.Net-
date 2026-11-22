using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Auth;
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
    int OrderCount);

public sealed record RoleResponse(Guid Id, string Name, int UserCount);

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

    // Checked against the AspNetRoles table, not a hard-coded list.
    [Required(ErrorMessage = "Role is required.")]
    [StringLength(64)]
    public string Role { get; set; } = AppRoles.Customer;
}

public sealed record UpdateUserRequest
{
    [Required(ErrorMessage = "Display name is required.")]
    [StringLength(60, MinimumLength = 2, ErrorMessage = "Display name must be between 2 and 60 characters.")]
    public string DisplayName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email is required.")]
    [StringLength(256, ErrorMessage = "Email must be 256 characters or fewer.")]
    [RegularExpression(ValidationRules.EmailPattern, ErrorMessage = "Enter a valid email address, e.g. name@example.com.")]
    public string Email { get; set; } = string.Empty;
}

public sealed record UpdateUserRoleRequest
{
    [Required(ErrorMessage = "Role is required.")]
    [StringLength(64)]
    public string Role { get; set; } = AppRoles.Customer;
}

public sealed record UpdateUserStatusRequest(bool IsActive);

public interface IUserManagementService
{
    Task<IReadOnlyList<AdminUserResponse>> ListAsync(string? search, string? role);
    Task<AdminUserResponse?> GetAsync(Guid id);
    Task<AdminUserResponse> CreateAsync(CreateUserRequest request);
    Task<AdminUserResponse> UpdateDetailsAsync(Guid id, UpdateUserRequest request);
    Task<AdminUserResponse> ChangeRoleAsync(Guid currentUserId, Guid id, string role);
    Task<AdminUserResponse> SetActiveAsync(Guid currentUserId, Guid id, bool isActive);
    Task<IReadOnlyList<RoleResponse>> GetRolesAsync();
}

public sealed class UserManagementService(
    ECommerceDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager) : IUserManagementService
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

    public async Task<AdminUserResponse> CreateAsync(CreateUserRequest request)
    {
        var role = await FindRoleAsync(request.Role);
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
        };

        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        var creation = await userManager.CreateAsync(user, request.Password);
        if (!creation.Succeeded)
        {
            throw new RequestValidationException(IdentityErrorMapper.ToFieldErrors(creation.Errors));
        }

        EnsureSucceeded(await userManager.AddToRoleAsync(user, role.Name!));
        await transaction.CommitAsync();

        return (await GetAsync(user.Id))!;
    }

    public async Task<AdminUserResponse> UpdateDetailsAsync(Guid id, UpdateUserRequest request)
    {
        var user = await FindUserAsync(id);
        var email = request.Email.Trim();

        var owner = await userManager.FindByEmailAsync(email);
        if (owner is not null && owner.Id != id)
        {
            throw new RequestValidationException(nameof(UpdateUserRequest.Email), "Another account already uses this email.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        user.DisplayName = request.DisplayName.Trim();
        if (!string.Equals(user.Email, email, StringComparison.Ordinal))
        {
            // These also refresh the normalized values and the security stamp (old tokens stop working).
            EnsureSucceeded(await userManager.SetEmailAsync(user, email));
            EnsureSucceeded(await userManager.SetUserNameAsync(user, email));
        }

        EnsureSucceeded(await userManager.UpdateAsync(user));
        await transaction.CommitAsync();

        return (await GetAsync(id))!;
    }

    public async Task<AdminUserResponse> ChangeRoleAsync(Guid currentUserId, Guid id, string roleName)
    {
        var role = await FindRoleAsync(roleName);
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
            .Select(role => new RoleResponse(role.Id, role.Name!, dbContext.UserRoles.Count(link => link.RoleId == role.Id)))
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
        var primaryRole = row.Roles.Contains(AppRoles.Admin) ? AppRoles.Admin : row.Roles.FirstOrDefault() ?? "None";
        return new AdminUserResponse(
            row.User.Id,
            row.User.DisplayName,
            row.User.Email ?? string.Empty,
            primaryRole,
            row.Roles.Order().ToList(),
            row.User.IsActive,
            row.User.CreatedAtUtc,
            row.OrderCount);
    }

    private async Task<IdentityRole<Guid>> FindRoleAsync(string roleName) =>
        await roleManager.FindByNameAsync(roleName.Trim())
            ?? throw new RequestValidationException("Role", $"'{roleName}' is not a valid role.");

    private async Task<ApplicationUser> FindUserAsync(Guid id) =>
        await userManager.FindByIdAsync(id.ToString()) ?? throw new NotFoundException("User not found.");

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
