using ECommerce.Api.Infrastructure.Persistence;
using ECommerce.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Infrastructure.Persistence.Seeding;

/// <summary>
/// Development sample data. Idempotent: categories and products are matched by name and only
/// missing ones are added, so admin edits to existing records are never overwritten.
/// </summary>
public static class DevelopmentProductSeeder
{
    private const string Unsplash = "https://images.unsplash.com/photo-";

    private sealed record SampleProduct(
        string Name,
        string Category,
        string Description,
        decimal Price,
        int Stock,
        string[] ImageIds,
        decimal? DiscountPercent = null,
        decimal? DiscountAmount = null);

    private static readonly (string Name, string Description)[] Categories =
    [
        ("Bags", "Everyday carry and weekend travel."),
        ("Kitchen", "Considered tools for cooking and coffee."),
        ("Lighting", "Lamps that set the mood."),
        ("Home Decor", "Pieces that make a house feel like home."),
        ("Tech", "Audio and gadgets with good design."),
        ("Footwear", "Comfortable shoes for every day."),
        ("Accessories", "Watches, eyewear and finishing touches."),
    ];

    private static readonly SampleProduct[] Products =
    [
        new("Canvas Weekender Bag", "Bags", "A durable everyday bag with a roomy main compartment.", 1850m, 18, ["1553062407-98eeb64c6a62"]),
        new("Leather Top-Handle Bag", "Bags", "A structured leather bag with a polished clasp and detachable strap.", 3400m, 7, ["1584917865442-de89df76afd3"], DiscountPercent: 10m),
        new("Ceramic Pour-Over Set", "Kitchen", "A glazed ceramic dripper and matching cup for slow mornings.", 1325m, 12, ["1495474472287-4d71bcdd2085", "1514228742587-6b1558fcca3d"]),
        new("Desk Light", "Lighting", "A compact adjustable lamp for focused evening work.", 2475m, 9, ["1507473885765-e6ed057f782c"]),
        new("Pendant Lamp", "Lighting", "A matte metal pendant that casts a soft, even pool of light.", 1990m, 14, ["1513506003901-1e6a229e2d15"], DiscountPercent: 15m),
        new("Stoneware Vase Duo", "Home Decor", "Two hand-finished stoneware vases in a soft matte glaze.", 890m, 22, ["1565193566173-7a0ee3dbe261"]),
        new("Lounge Armchair", "Home Decor", "A sculpted armchair with a deep seat, made for long afternoons.", 8900m, 3, ["1524758631624-e2822e304c36"]),
        new("Over-Ear Headphones", "Tech", "Closed-back headphones with a balanced sound and plush ear cushions.", 2650m, 16, ["1505740420928-5e560c06d30e", "1583394838336-acd977736f90"], DiscountAmount: 300m),
        new("Instant Camera", "Tech", "A playful instant camera that prints photos in seconds.", 4200m, 0, ["1526170375885-4d8ecf77b99f"]),
        new("Everyday Sneakers", "Footwear", "Lightweight sneakers with a cushioned sole for all-day comfort.", 2200m, 25, ["1542291026-7eec264c27ff", "1491553895911-0055eca6402d", "1560769629-975ec94e6a86"], DiscountPercent: 20m),
        new("Minimal Wristwatch", "Accessories", "A clean dial, a slim case and a strap that goes with everything.", 3150m, 11, ["1523275335684-37898b6baf30", "1546868871-7041f2a55e12"]),
        new("Classic Sunglasses", "Accessories", "Timeless frames with UV400 lenses.", 1150m, 30, ["1572635196237-14b3f281503f"]),
    ];

    public static async Task SeedAsync(ECommerceDbContext database)
    {
        var categories = await database.Categories.ToDictionaryAsync(category => category.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, description) in Categories)
        {
            if (!categories.ContainsKey(name))
            {
                var category = new Category { Name = name, Description = description };
                database.Categories.Add(category);
                categories[name] = category;
            }
        }

        await database.SaveChangesAsync();

        var existing = await database.Products.ToDictionaryAsync(product => product.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var sample in Products)
        {
            var categoryId = categories[sample.Category].Id;

            if (existing.TryGetValue(sample.Name, out var product))
            {
                // Products created before categories existed were put in "General"; give samples their real category.
                if (product.CategoryId == Category.GeneralCategoryId)
                {
                    product.CategoryId = categoryId;
                }

                continue;
            }

            product = new Product
            {
                Name = sample.Name,
                Description = sample.Description,
                StockQuantity = sample.Stock,
                CategoryId = categoryId,
            };
            product.SetPricing(sample.Price, sample.DiscountPercent, sample.DiscountAmount);

            for (var index = 0; index < sample.ImageIds.Length; index++)
            {
                product.Images.Add(new ProductImage
                {
                    Url = $"{Unsplash}{sample.ImageIds[index]}?w=1200",
                    IsPrimary = index == 0,
                    SortOrder = index,
                });
            }

            database.Products.Add(product);
        }

        await database.SaveChangesAsync();
    }
}
