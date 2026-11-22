using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Features.Catalog;

/// <summary>
/// The only code that changes stock quantities. Both methods are single atomic UPDATE statements, so two
/// requests can't read the same stock and both take it. They run inside the caller's transaction.
/// </summary>
public interface IInventoryService
{
    /// <summary>
    /// Takes <paramref name="quantity"/> units with "UPDATE ... WHERE StockQuantity >= quantity". If another order took
    /// the stock in the meantime, no row matches and this returns false, instead of the stock going negative.
    /// </summary>
    Task<bool> TryTakeAsync(int productId, int quantity);

    /// <summary>Puts units back (a cancelled order).</summary>
    Task ReturnAsync(int productId, int quantity);

    /// <summary>True if the product is on sale and has at least <paramref name="quantity"/> units (nothing is taken).</summary>
    Task<bool> IsAvailableAsync(int productId, int quantity);
}

public sealed class InventoryService(ECommerceDbContext dbContext) : IInventoryService
{
    public async Task<bool> TryTakeAsync(int productId, int quantity) =>
        await dbContext.Products
            .Where(product => product.Id == productId && product.IsActive && product.StockQuantity >= quantity)
            .ExecuteUpdateAsync(setters => setters.SetProperty(product => product.StockQuantity, product => product.StockQuantity - quantity)) == 1;

    public Task ReturnAsync(int productId, int quantity) =>
        dbContext.Products
            .Where(product => product.Id == productId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(product => product.StockQuantity, product => product.StockQuantity + quantity));

    public Task<bool> IsAvailableAsync(int productId, int quantity) =>
        dbContext.Products.AnyAsync(product => product.Id == productId && product.IsActive && product.StockQuantity >= quantity);
}
