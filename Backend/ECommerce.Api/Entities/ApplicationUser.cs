using Microsoft.AspNetCore.Identity;

namespace ECommerce.Api.Entities;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public required string DisplayName { get; set; }

    /// <summary>Deactivated users can't sign in, and their existing tokens stop working.</summary>
    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<Order> Orders { get; } = new List<Order>();
}
