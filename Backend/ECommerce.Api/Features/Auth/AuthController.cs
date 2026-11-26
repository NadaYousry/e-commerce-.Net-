using ECommerce.Api.Common;
using ECommerce.Api.Features.Carts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Features.Auth;

/// <summary>
/// Sign-up, sign-in and sign-out. Problems (duplicate email, wrong password, locked account) are thrown by
/// AuthService and turned into ProblemDetails responses by ApiExceptionHandler, like everywhere else.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public sealed class AuthController(IAuthService authService, GuestCartCookie guestCartCookie) : ControllerBase
{
    // The browser's guest cart (if any) is passed along, so it can be merged into the account's cart.
    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register([FromBody] RegisterRequest request) =>
        Created(string.Empty, await authService.RegisterAsync(request, guestCartCookie.ReadTokenHash(HttpContext)));

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest request) =>
        Ok(await authService.LoginAsync(request, guestCartCookie.ReadTokenHash(HttpContext)));

    // Hands the customer's cart to this browser's guest cookie (creating the cookie if needed),
    // so the products are still in the cart after signing out.
    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await authService.LogoutAsync(User.GetUserId(), guestCartCookie.IssueOrRenew(HttpContext));
        return NoContent();
    }

    // The link in the staff invitation email. Anonymous: the signed, expiring token in the link is the proof.
    [HttpPost("accept-invitation")]
    public async Task<ActionResult<AuthResponse>> AcceptInvitation([FromBody] AcceptInvitationRequest request) =>
        Ok(await authService.AcceptInvitationAsync(request));

    // Plain [Authorize] (no roles), so it also accepts the restricted token of a user who still has a temporary password.
    [Authorize]
    [HttpPost("change-password")]
    public async Task<ActionResult<AuthResponse>> ChangePassword([FromBody] ChangePasswordRequest request) =>
        Ok(await authService.ChangePasswordAsync(User.GetUserId(), request));
}
