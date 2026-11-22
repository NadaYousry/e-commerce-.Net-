using System.Security.Claims;
using ECommerce.Api.Entities;
using ECommerce.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Controllers;

// Only admins reach any of these endpoints. Business rules (valid roles, no self-demotion,
// keep at least one active admin) live in UserManagementService.
[ApiController]
[Route("api/admin")]
[Authorize(Roles = AppRoles.Admin)]
public sealed class AdminUsersController(IUserManagementService users) : ControllerBase
{
    [HttpGet("users")]
    public async Task<ActionResult<IReadOnlyList<AdminUserResponse>>> GetUsers([FromQuery] string? search, [FromQuery] string? role) =>
        Ok(await users.ListAsync(search, role));

    [HttpGet("users/{id:guid}")]
    public async Task<ActionResult<AdminUserResponse>> GetUser(Guid id)
    {
        var user = await users.GetAsync(id);
        return user is null ? NotFound() : Ok(user);
    }

    [HttpPost("users")]
    public async Task<ActionResult<AdminUserResponse>> CreateUser([FromBody] CreateUserRequest request)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var created = await users.CreateAsync(request);
        return CreatedAtAction(nameof(GetUser), new { id = created.Id }, created);
    }

    [HttpPut("users/{id:guid}")]
    public async Task<ActionResult<AdminUserResponse>> UpdateUser(Guid id, [FromBody] UpdateUserRequest request)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        return Ok(await users.UpdateDetailsAsync(id, request));
    }

    [HttpPut("users/{id:guid}/role")]
    public async Task<ActionResult<AdminUserResponse>> UpdateRole(Guid id, [FromBody] UpdateUserRoleRequest request)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        return Ok(await users.ChangeRoleAsync(CurrentUserId(), id, request.Role));
    }

    [HttpPut("users/{id:guid}/status")]
    public async Task<ActionResult<AdminUserResponse>> UpdateStatus(Guid id, [FromBody] UpdateUserStatusRequest request) =>
        Ok(await users.SetActiveAsync(CurrentUserId(), id, request.IsActive));

    [HttpGet("roles")]
    public async Task<ActionResult<IReadOnlyList<RoleResponse>>> GetRoles() => Ok(await users.GetRolesAsync());

    // The caller's id comes from the validated token, never from the request body.
    private Guid CurrentUserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new ForbiddenException("Your session is invalid. Please sign in again.");
}
