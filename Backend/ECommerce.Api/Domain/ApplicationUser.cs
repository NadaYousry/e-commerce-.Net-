using Microsoft.AspNetCore.Identity;

namespace ECommerce.Api.Domain;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public required string DisplayName { get; set; }

    /// <summary>Deactivated users can't sign in, and their existing tokens stop working.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// True for staff accounts an admin created with a temporary password, until the user chooses their own
    /// (through the invitation link or by changing it after signing in). Until then their token carries no roles,
    /// so the only thing they can do is set a new password.
    /// </summary>
    public bool MustChangePassword { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<Order> Orders { get; } = new List<Order>();
}
