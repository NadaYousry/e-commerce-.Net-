using System.Text.Json.Serialization;
using System.ComponentModel.DataAnnotations;
using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Carts;
using ECommerce.Api.Features.Notifications;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;

namespace ECommerce.Api.Features.Auth;

public sealed record RegisterRequest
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
}

public sealed record LoginRequest
{
    [Required(ErrorMessage = "Email is required.")]
    [RegularExpression(ValidationRules.EmailPattern, ErrorMessage = "Enter a valid email address, e.g. name@example.com.")]
    public string Email { get; set; } = string.Empty;

    // Passwords are compared exactly as typed, so they skip the global trimming converter.
    [JsonConverter(typeof(RawStringConverter))]
    [Required(ErrorMessage = "Password is required.")]
    public string Password { get; set; } = string.Empty;
}

/// <summary>Accepting a staff invitation: the link's user id and token, plus the password the user chose.</summary>
public sealed record AcceptInvitationRequest
{
    [Required(ErrorMessage = "The invitation link is incomplete.")]
    public Guid? UserId { get; set; }

    [JsonConverter(typeof(RawStringConverter))]
    [Required(ErrorMessage = "The invitation link is incomplete.")]
    public string Token { get; set; } = string.Empty;

    [JsonConverter(typeof(RawStringConverter))]
    [Required(ErrorMessage = "Password is required.")]
    [StringLength(100, MinimumLength = ValidationRules.PasswordMinLength, ErrorMessage = "Password must be between 8 and 100 characters.")]
    public string NewPassword { get; set; } = string.Empty;
}

public sealed record ChangePasswordRequest
{
    [JsonConverter(typeof(RawStringConverter))]
    [Required(ErrorMessage = "Current password is required.")]
    public string CurrentPassword { get; set; } = string.Empty;

    [JsonConverter(typeof(RawStringConverter))]
    [Required(ErrorMessage = "Password is required.")]
    [StringLength(100, MinimumLength = ValidationRules.PasswordMinLength, ErrorMessage = "Password must be between 8 and 100 characters.")]
    public string NewPassword { get; set; } = string.Empty;
}

/// <param name="CartNotices">What changed while the guest cart was merged into the account's cart (e.g. a sold-out item).</param>
/// <param name="MustChangePassword">
/// The user signed in with an admin-issued temporary password. The token carries no roles until they change it,
/// so every endpoint except change-password and logout refuses it.
/// </param>
public sealed record AuthResponse(
    string Token,
    string Email,
    string DisplayName,
    IReadOnlyCollection<string> Roles,
    IReadOnlyList<string>? CartNotices = null,
    bool MustChangePassword = false);

public interface IAuthService
{
    /// <param name="guestCartTokenHash">The browser's guest cart, if any. Its items move into the new account's cart.</param>
    Task<AuthResponse> RegisterAsync(RegisterRequest request, string? guestCartTokenHash = null);

    /// <param name="guestCartTokenHash">The browser's guest cart, if any. It is merged into the customer's cart.</param>
    /// <exception cref="UnauthenticatedException">Wrong email or password (401).</exception>
    /// <exception cref="ForbiddenException">Deactivated or temporarily locked account (403).</exception>
    Task<AuthResponse> LoginAsync(LoginRequest request, string? guestCartTokenHash = null);

    /// <summary>
    /// JWTs are stateless, so signing out is mostly the browser forgetting its token. The server's part is the
    /// cart: it moves to the browser's guest token so the products stay in the cart after sign-out.
    /// </summary>
    Task LogoutAsync(Guid userId, string guestCartTokenHash);

    /// <summary>Sets the password of an invited staff user from their email link, then signs them in.</summary>
    Task<AuthResponse> AcceptInvitationAsync(AcceptInvitationRequest request);

    /// <summary>Changes the signed-in user's password and returns a fresh token (the old one stops working).</summary>
    Task<AuthResponse> ChangePasswordAsync(Guid userId, ChangePasswordRequest request);
}

public sealed class AuthService(
    UserManager<ApplicationUser> userManager,
    IJwtTokenService jwtTokenService,
    ECommerceDbContext dbContext,
    ICartService cartService,
    INotificationEmails notificationEmails,
    ILogger<AuthService> logger) : IAuthService
{
    // Public sign-up always creates a Customer. The request has no role field, so a role can't be over-posted;
    // only admins can create users with other roles (AdminUsersController).
    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, string? guestCartTokenHash = null)
    {
        // Required fields were already checked by the request's validation attributes ([ApiController] returns 400).
        var email = request.Email.Trim();
        var displayName = request.DisplayName.Trim();

        var existingUser = await userManager.FindByEmailAsync(email);
        if (existingUser is not null)
        {
            throw new RequestValidationException("Email", "An account with this email already exists. Try signing in instead.");
        }

        var user = new ApplicationUser
        {
            DisplayName = displayName,
            Email = email,
            UserName = email,
        };

        // The user row and its role link are saved together: no user is left without a role.
        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        //  secuirity stamp is generated automatically by UserManager.CreateAsync, so the token issued below is valid immediately.
        var creation = await userManager.CreateAsync(user, request.Password);
        if (!creation.Succeeded)
        {
            throw new RequestValidationException(IdentityErrorMapper.ToFieldErrors(creation.Errors));
        }

        var roleResult = await userManager.AddToRoleAsync(user, AppRoles.Customer);
        if (!roleResult.Succeeded)
        {
            throw new InvalidOperationException($"Could not assign the Customer role: {string.Join(" ", roleResult.Errors.Select(e => e.Description))}");
        }

        // Queued in the same transaction: the welcome email exists only if the account does.
        await notificationEmails.QueueWelcomeAsync(user.Id);
        await transaction.CommitAsync();

        // A visitor who shopped first and then registered keeps the cart they built.
        var notices = await MergeGuestCartAsync(guestCartTokenHash, user.Id);
        return await CreateResponseAsync(user, notices);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, string? guestCartTokenHash = null)
    {
        // The same message for "no such email" and "wrong password", so the response doesn't reveal which emails exist.
        var invalid = new UnauthenticatedException("Invalid email or password.");
        var user = await userManager.FindByEmailAsync(request.Email.Trim()) ?? throw invalid;

        // Lockout against password guessing: after 5 wrong passwords in a row the account is locked for
        // 5 minutes (Identity's defaults), even if the next password is right. This is what SignInManager does.
        if (await userManager.IsLockedOutAsync(user))
        {
            throw new ForbiddenException("Too many failed sign-in attempts. Please try again in a few minutes.");
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            await userManager.AccessFailedAsync(user);
            throw invalid;
        }

        await userManager.ResetAccessFailedCountAsync(user);

        // Only revealed after a correct password, so it doesn't tell strangers which emails exist.
        if (!user.IsActive)
        {
            throw new ForbiddenException("This account has been deactivated. Please contact the store for help.");
        }

        // Only customers have carts. Staff (admin/editor) signing in leave the guest cart with the browser.
        var notices = await userManager.IsInRoleAsync(user, AppRoles.Customer)
            ? await MergeGuestCartAsync(guestCartTokenHash, user.Id)
            : null;
        return await CreateResponseAsync(user, notices);
    }

    public Task LogoutAsync(Guid userId, string guestCartTokenHash) =>
        cartService.MoveUserCartToGuestAsync(userId, guestCartTokenHash);

    /// <summary>
    /// The sign-in itself already succeeded. If merging the cart fails (a database hiccup), the user still
    /// gets signed in: the guest cart stays untouched on its cookie and is merged at the next sign-in.
    /// </summary>
    private async Task<IReadOnlyList<string>?> MergeGuestCartAsync(string? guestCartTokenHash, Guid userId)
    {
        if (guestCartTokenHash is null)
        {
            return null;
        }

        try
        {
            return await cartService.MergeGuestCartIntoUserCartAsync(guestCartTokenHash, userId);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not merge the guest cart into the cart of user {UserId}.", userId);
            return null;
        }
    }

    public async Task<AuthResponse> AcceptInvitationAsync(AcceptInvitationRequest request)
    {
        // Same message for an unknown user, a used link and an expired one: the link alone proves nothing more.
        var invalidLink = new RequestValidationException("Token", "This invitation link is invalid, expired or already used. Ask an admin to send a new one, or sign in with your temporary password.");
        var user = await userManager.FindByIdAsync(request.UserId!.Value.ToString());
        if (user is null || !user.MustChangePassword)
        {
            throw invalidLink;
        }

        if (!user.IsActive)
        {
            throw new ForbiddenException("This account has been deactivated. Please contact the store for help.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        // Checks the token (signature, expiry, SecurityStamp) and the password rules, then sets the password and
        // issues a new stamp, which makes this link (and any token from the temporary password) unusable.
        var result = await userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.InvalidToken)))
            {
                throw invalidLink;
            }

            throw new RequestValidationException(NewPasswordErrors(result.Errors));
        }

        await CompletePasswordChangeAsync(user);
        await transaction.CommitAsync();
        return await CreateResponseAsync(user);
    }

    public async Task<AuthResponse> ChangePasswordAsync(Guid userId, ChangePasswordRequest request)
    {
        var user = await userManager.FindByIdAsync(userId.ToString()) ?? throw new UnauthenticatedException("Please sign in again.");

        if (request.NewPassword == request.CurrentPassword)
        {
            throw new RequestValidationException(nameof(ChangePasswordRequest.NewPassword), "Choose a password that's different from your current one.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        // Also issues a new SecurityStamp: tokens from before the change (including the restricted one) stop working.
        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.PasswordMismatch)))
            {
                throw new RequestValidationException(nameof(ChangePasswordRequest.CurrentPassword), "Your current password is incorrect.");
            }

            throw new RequestValidationException(NewPasswordErrors(result.Errors));
        }

        await CompletePasswordChangeAsync(user);
        await transaction.CommitAsync();
        return await CreateResponseAsync(user);
    }

    private async Task CompletePasswordChangeAsync(ApplicationUser user)
    {
        if (!user.MustChangePassword)
        {
            return;
        }

        user.MustChangePassword = false;
        var update = await userManager.UpdateAsync(user);
        if (!update.Succeeded)
        {
            throw new InvalidOperationException($"Could not update the user: {string.Join(" ", update.Errors.Select(e => e.Description))}");
        }
    }

    // Identity reports password-rule failures under "Password"; these forms call the field "NewPassword".
    private static Dictionary<string, string[]> NewPasswordErrors(IEnumerable<IdentityError> errors) =>
        IdentityErrorMapper.ToFieldErrors(errors)
            .ToDictionary(pair => pair.Key == "Password" ? nameof(ChangePasswordRequest.NewPassword) : pair.Key, pair => pair.Value);

    private async Task<AuthResponse> CreateResponseAsync(ApplicationUser user, IReadOnlyList<string>? cartNotices = null)
    {
        var roles = (await userManager.GetRolesAsync(user)).ToList();
        // Until a temporary password is replaced, the token has no roles: [Authorize(Roles = ...)] refuses it
        // everywhere, and only [Authorize] endpoints (change-password, logout) accept it.
        var token = jwtTokenService.GenerateToken(user, user.MustChangePassword ? [] : roles);
        return new AuthResponse(token, user.Email!, user.DisplayName, roles, cartNotices is { Count: > 0 } ? cartNotices : null, user.MustChangePassword);
    }
}
