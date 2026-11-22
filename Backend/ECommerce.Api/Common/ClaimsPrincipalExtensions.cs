using System.Security.Claims;
using ECommerce.Api.Services;

namespace ECommerce.Api.Common;

public static class ClaimsPrincipalExtensions
{
    /// <summary>The signed-in user's id, read from the validated JWT (never from the request body).</summary>
    public static Guid GetUserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new ForbiddenException("Your session is invalid. Please sign in again.");
}
