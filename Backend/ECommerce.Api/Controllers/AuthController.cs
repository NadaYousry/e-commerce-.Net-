using ECommerce.Api.Common;
using ECommerce.Api.Features.Carts;
using ECommerce.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AuthController(IAuthService authService, GuestCartCookie guestCartCookie) : ControllerBase
{
    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register([FromBody] RegisterRequest request)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        // Duplicate email / weak password come back as RequestValidationException,
        // which ApiExceptionHandler turns into a 400 with field errors.
        var response = await authService.RegisterAsync(request, guestCartCookie.ReadTokenHash(HttpContext));
        if (response is null)
        {
            return Problem(title: "Registration details are incomplete.", statusCode: StatusCodes.Status400BadRequest);
        }

        return Created(string.Empty, response);
    }

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest request)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var response = await authService.LoginAsync(request, guestCartCookie.ReadTokenHash(HttpContext));
        if (response is null)
        {
            return Problem(title: "Invalid email or password.", statusCode: StatusCodes.Status401Unauthorized);
        }

        return Ok(response);
    }

    // Hands the customer's cart to this browser's guest cookie (creating the cookie if needed),
    // so the products are still in the cart after signing out.
    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await authService.LogoutAsync(User.GetUserId(), guestCartCookie.IssueOrRenew(HttpContext));
        return NoContent();
    }
}
