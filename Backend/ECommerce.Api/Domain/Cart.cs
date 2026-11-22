using ECommerce.Api.Entities;

namespace ECommerce.Api.Domain;

/// <summary>
/// A shopping cart stored in the database. It belongs to exactly one owner:
/// a signed-in customer (<see cref="UserId"/>) or an anonymous visitor (<see cref="GuestTokenHash"/>).
/// A database check constraint guarantees that exactly one of the two is set.
/// </summary>
public sealed class Cart
{
    public int Id { get; set; }

    public Guid? UserId { get; set; }
    public ApplicationUser? User { get; set; }

    /// <summary>
    /// SHA-256 hash of the random token kept in the visitor's HttpOnly cookie. The token itself is never
    /// stored, so someone who reads the database still can't use it to open another visitor's cart.
    /// </summary>
    public string? GuestTokenHash { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Updated on every change. Guest carts untouched for a while are deleted by a background job.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }

    public ICollection<CartItem> Items { get; } = new List<CartItem>();
}

/// <summary>One product in a cart. Prices are not stored here: they are always read from the product when the cart is shown.</summary>
public sealed class CartItem
{
    public int Id { get; set; }
    public int CartId { get; set; }
    public Cart Cart { get; set; } = null!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int Quantity { get; set; }
    public DateTimeOffset AddedAtUtc { get; set; }
}

public static class CartRules
{
    /// <summary>Same upper bound checkout accepts per line.</summary>
    public const int MaxQuantityPerLine = 1000;

    public const int MaxDistinctProducts = 100;
}
