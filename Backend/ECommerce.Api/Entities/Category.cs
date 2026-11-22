namespace ECommerce.Api.Entities;

public sealed class Category
{
    // Created by the ProductCatalog migration; existing products were moved into it.
    public const int GeneralCategoryId = 1;

    public int Id { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public ICollection<Product> Products { get; } = new List<Product>();
}
