namespace ECommerce.Api.Features.Auth;

/// <summary>
/// Staff (Admin/Editor) accounts are created by an admin with a temporary password. The new user gets an email with
/// a one-time link to choose their own password. If they sign in with the temporary password instead, they must
/// change it before they can do anything else (ApplicationUser.MustChangePassword).
/// </summary>
public static class StaffInvitation
{
    /// <summary>How long the "set your password" link works. An admin can resend a fresh one at any time.</summary>
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromDays(3);
}
