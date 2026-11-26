using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Features.Admin;

// Only admins reach any of these endpoints. Business rules (staff-only roles, no self-demotion,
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
        var created = await users.CreateAsync(User.GetUserId(), request);
        return CreatedAtAction(nameof(GetUser), new { id = created.Id }, created);
    }

    [HttpPost("users/{id:guid}/invitation")]
    public async Task<ActionResult<AdminUserResponse>> ResendInvitation(Guid id) =>
        Ok(await users.ResendInvitationAsync(User.GetUserId(), id));

    [HttpPut("users/{id:guid}")]
    public async Task<ActionResult<AdminUserResponse>> UpdateUser(Guid id, [FromBody] UpdateUserRequest request) =>
        Ok(await users.UpdateDetailsAsync(id, request));

    // The acting admin's id comes from the validated token, never from the request body.
    [HttpPut("users/{id:guid}/role")]
    public async Task<ActionResult<AdminUserResponse>> UpdateRole(Guid id, [FromBody] UpdateUserRoleRequest request) =>
        Ok(await users.ChangeRoleAsync(User.GetUserId(), id, request.Role));

    [HttpPut("users/{id:guid}/status")]
    public async Task<ActionResult<AdminUserResponse>> UpdateStatus(Guid id, [FromBody] UpdateUserStatusRequest request) =>
        Ok(await users.SetActiveAsync(User.GetUserId(), id, request.IsActive));

    [HttpGet("roles")]
    public async Task<ActionResult<IReadOnlyList<RoleResponse>>> GetRoles() => Ok(await users.GetRolesAsync());
}
