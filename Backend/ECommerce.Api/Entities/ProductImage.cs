namespace ECommerce.Api.Entities;

public sealed class ProductImage
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    /// <summary>What the browser loads: an absolute URL, or a path such as /uploads/products/abc.jpg.</summary>
    public required string Url { get; set; }

    /// <summary>Set only for files this app stored itself, so they can be deleted from storage. Null for external URLs.</summary>
    public string? StorageKey { get; set; }

    public bool IsPrimary { get; set; }
    public int SortOrder { get; set; }
}
