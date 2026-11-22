using ECommerce.Api.Domain;
using ECommerce.Api.Infrastructure.FileStorage;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Tests;

/// <summary>An in-memory SQLite database that lives as long as the test class instance.</summary>
public abstract class SqliteTestBase : IDisposable
{
    protected readonly SqliteConnection Connection;

    protected SqliteTestBase()
    {
        Connection = new SqliteConnection("Data Source=:memory:");
        Connection.Open();
    }

    protected ECommerceDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ECommerceDbContext>()
            .UseSqlite(Connection)
            .Options;

        var context = new ECommerceDbContext(options);
        context.Database.EnsureCreated();
        return context;
    }

    public virtual void Dispose()
    {
        Connection.Dispose();
        GC.SuppressFinalize(this);
    }
}

public static class TestData
{
    public static Product Product(
        string name,
        decimal price = 100m,
        int stock = 3,
        bool isActive = true,
        int categoryId = Category.GeneralCategoryId,
        decimal? discountPercent = null,
        decimal? discountAmount = null,
        string? imageUrl = "https://example.com/product.jpg")
    {
        var product = new Product
        {
            Name = name,
            Description = $"{name} description",
            StockQuantity = stock,
            IsActive = isActive,
            CategoryId = categoryId,
        };
        product.SetPricing(price, discountPercent, discountAmount);

        if (imageUrl is not null)
        {
            product.Images.Add(new ProductImage { Url = imageUrl, IsPrimary = true });
        }

        return product;
    }

    public static ApplicationUser User(string email) => new()
    {
        DisplayName = email.Split('@')[0],
        Email = email,
        UserName = email,
        NormalizedEmail = email.ToUpperInvariant(),
        NormalizedUserName = email.ToUpperInvariant(),
    };
}

/// <summary>Keeps "uploaded" files in memory so tests never touch the disk.</summary>
public sealed class InMemoryFileStorage : IFileStorage
{
    public Dictionary<string, byte[]> Files { get; } = new();
    public Dictionary<string, DateTimeOffset> Modified { get; } = new();

    public async Task<string> SaveAsync(Stream content, string folder, string extension, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        var key = $"{folder}/{Guid.NewGuid():N}{extension}";
        Files[key] = buffer.ToArray();
        Modified[key] = DateTimeOffset.UtcNow;
        return key;
    }

    public Task<string> CopyAsync(string sourceKey, string destinationFolder, CancellationToken cancellationToken = default) =>
        SaveAsync(new MemoryStream(Files[sourceKey]), destinationFolder, Path.GetExtension(sourceKey), cancellationToken);

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        Files.Remove(storageKey);
        Modified.Remove(storageKey);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<StoredFile>> ListAsync(string folder, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StoredFile>>(Files.Keys
            .Where(key => key.StartsWith($"{folder}/", StringComparison.Ordinal))
            .Select(key => new StoredFile(key, Modified[key]))
            .ToList());

    public string GetPublicUrl(string storageKey) => $"/uploads/{storageKey}";
}
