using System.ComponentModel.DataAnnotations;
using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Checkout;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Features.Carts;

public sealed record AddCartItemRequest(
    [Range(1, int.MaxValue, ErrorMessage = "Product id is invalid.")]
    int ProductId,
    [Range(1, CartRules.MaxQuantityPerLine, ErrorMessage = "Quantity must be between 1 and 1000.")]
    int Quantity = 1);

public sealed record UpdateCartItemRequest(
    [Range(0, CartRules.MaxQuantityPerLine, ErrorMessage = "Quantity must be between 0 and 1000.")]
    int Quantity);

/// <summary>
/// The cart as the frontend shows it. Every price, discount and total comes from the database at the time
/// of the request (via IOrderPricingService), never from anything the browser stored.
/// There is no delivery fee here: it depends on the country, which is chosen at checkout.
/// </summary>
/// <param name="Total">Products only: Subtotal - DiscountTotal, before delivery.</param>
public sealed record CartResponse(
    IReadOnlyList<QuoteLine> Lines,
    int ItemCount,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal Total,
    string CurrencyCode,
    bool HasIssues,
    // Messages about adjustments the server made, e.g. "Only 3 of 'Lamp' available".
    IReadOnlyList<string> Notices);

public interface ICartService
{
    Task<CartResponse> GetAsync(CartOwner owner);
    Task<CartResponse> AddItemAsync(CartOwner owner, int productId, int quantity);
    Task<CartResponse> SetQuantityAsync(CartOwner owner, int productId, int quantity);
    Task<CartResponse> RemoveItemAsync(CartOwner owner, int productId);
    Task<CartResponse> ClearAsync(CartOwner owner);

    /// <summary>Called after sign-in: moves the guest's items into the customer's cart. Returns notices for the user.</summary>
    Task<IReadOnlyList<string>> MergeGuestCartIntoUserCartAsync(string guestTokenHash, Guid userId);

    /// <summary>Called on sign-out: the customer's cart moves to the browser's guest token, so it stays visible.</summary>
    Task MoveUserCartToGuestAsync(Guid userId, string guestTokenHash);

    /// <summary>What checkout will order: the customer's cart lines (product + quantity only).</summary>
    Task<IReadOnlyList<CheckoutLineRequest>> GetLinesAsync(Guid userId);

    /// <summary>Empties the customer's cart. Joins the caller's transaction, so checkout can clear it atomically with the order.</summary>
    Task ClearUserCartAsync(Guid userId);

    Task<int> DeleteAbandonedGuestCartsAsync(DateTimeOffset notUpdatedSince, CancellationToken cancellationToken = default);
}

public sealed class CartService(
    ECommerceDbContext dbContext,
    IOrderPricingService pricingService,
    TimeProvider timeProvider) : ICartService
{
    private sealed record ProductStock(int Id, string Name, bool IsActive, int StockQuantity);

    public Task<CartResponse> GetAsync(CartOwner owner) => BuildResponseAsync(owner, []);

    public async Task<CartResponse> AddItemAsync(CartOwner owner, int productId, int quantity)
    {
        RequireOwner(owner);
        var notices = new List<string>();

        await InTransactionAsync(async () =>
        {
            var product = await FindProductAsync(productId);
            if (product is null || !product.IsActive)
            {
                throw new NotFoundException("This product is no longer available.");
            }

            if (product.StockQuantity == 0)
            {
                throw new BusinessRuleException($"“{product.Name}” is out of stock.");
            }

            var now = timeProvider.GetUtcNow();
            var cart = await LoadCartAsync(owner);
            if (cart is null)
            {
                cart = new Cart { UserId = owner.UserId, GuestTokenHash = owner.GuestTokenHash, CreatedAtUtc = now };
                dbContext.Carts.Add(cart);
            }

            var item = cart.Items.SingleOrDefault(candidate => candidate.ProductId == productId);
            if (item is null)
            {
                if (cart.Items.Count >= CartRules.MaxDistinctProducts)
                {
                    throw new BusinessRuleException($"A cart can hold at most {CartRules.MaxDistinctProducts} different products.");
                }

                item = new CartItem { ProductId = productId, AddedAtUtc = now };
                cart.Items.Add(item);
            }

            // Adding the same product again increases the quantity, capped at what's in stock.
            item.Quantity = CapToStock(product, item.Quantity + quantity, notices);
            cart.UpdatedAtUtc = now;
            await dbContext.SaveChangesAsync();
        });

        return await BuildResponseAsync(owner, notices);
    }

    public async Task<CartResponse> SetQuantityAsync(CartOwner owner, int productId, int quantity)
    {
        if (quantity == 0)
        {
            return await RemoveItemAsync(owner, productId);
        }

        var notices = new List<string>();
        await InTransactionAsync(async () =>
        {
            var cart = owner.IsNone ? null : await LoadCartAsync(owner);
            var item = cart?.Items.SingleOrDefault(candidate => candidate.ProductId == productId)
                ?? throw new NotFoundException("This product isn't in your cart.");

            var product = await FindProductAsync(productId);
            if (product is null || !product.IsActive)
            {
                throw new BusinessRuleException("This product is no longer available. Please remove it from your cart.");
            }

            if (product.StockQuantity == 0)
            {
                throw new BusinessRuleException($"“{product.Name}” is out of stock.");
            }

            item.Quantity = CapToStock(product, quantity, notices);
            cart!.UpdatedAtUtc = timeProvider.GetUtcNow();
            await dbContext.SaveChangesAsync();
        });

        return await BuildResponseAsync(owner, notices);
    }

    // Removing something that isn't there is not an error: the end result is the same.
    public async Task<CartResponse> RemoveItemAsync(CartOwner owner, int productId)
    {
        if (!owner.IsNone)
        {
            await InTransactionAsync(async () =>
            {
                var cart = await LoadCartAsync(owner);
                var item = cart?.Items.SingleOrDefault(candidate => candidate.ProductId == productId);
                if (item is not null)
                {
                    cart!.Items.Remove(item);
                    cart.UpdatedAtUtc = timeProvider.GetUtcNow();
                    await dbContext.SaveChangesAsync();
                }
            });
        }

        return await BuildResponseAsync(owner, []);
    }

    public async Task<CartResponse> ClearAsync(CartOwner owner)
    {
        if (!owner.IsNone)
        {
            await CartsOf(owner).SelectMany(cart => cart.Items).ExecuteDeleteAsync();
        }

        return await BuildResponseAsync(owner, []);
    }

    public async Task<IReadOnlyList<string>> MergeGuestCartIntoUserCartAsync(string guestTokenHash, Guid userId)
    {
        var notices = new List<string>();
        await InTransactionAsync(async () =>
        {
            var guestCart = await LoadCartAsync(CartOwner.ForGuest(guestTokenHash));
            if (guestCart is null)
            {
                return;
            }

            var userCart = await LoadCartAsync(CartOwner.ForUser(userId));
            await MergeAsync(guestCart, userCart, CartOwner.ForUser(userId), notices, validate: true);
        });

        return notices;
    }

    public Task MoveUserCartToGuestAsync(Guid userId, string guestTokenHash) =>
        InTransactionAsync(async () =>
        {
            var userCart = await LoadCartAsync(CartOwner.ForUser(userId));
            if (userCart is null)
            {
                return;
            }

            var guestCart = await LoadCartAsync(CartOwner.ForGuest(guestTokenHash));
            // A move, not a copy: copying would double every quantity when the user signs in again and the carts merge.
            await MergeAsync(userCart, guestCart, CartOwner.ForGuest(guestTokenHash), notices: null, validate: false);
        });

    public async Task<IReadOnlyList<CheckoutLineRequest>> GetLinesAsync(Guid userId) =>
        await CartsOf(CartOwner.ForUser(userId))
            .SelectMany(cart => cart.Items)
            .OrderBy(item => item.Id)
            .Select(item => new CheckoutLineRequest(item.ProductId, item.Quantity))
            .ToListAsync();

    public async Task ClearUserCartAsync(Guid userId) =>
        await CartsOf(CartOwner.ForUser(userId)).SelectMany(cart => cart.Items).ExecuteDeleteAsync();

    public async Task<int> DeleteAbandonedGuestCartsAsync(DateTimeOffset notUpdatedSince, CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var abandoned = dbContext.Carts.Where(cart => cart.GuestTokenHash != null && cart.UpdatedAtUtc < notUpdatedSince);
        await abandoned.SelectMany(cart => cart.Items).ExecuteDeleteAsync(cancellationToken);
        var deleted = await abandoned.ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return deleted;
    }

    /// <summary>
    /// Moves every item of <paramref name="source"/> into <paramref name="target"/> (or simply hands the source cart
    /// to the new owner if there is no target yet). The same product's quantities are added together.
    /// With <paramref name="validate"/>, products that are gone are dropped and quantities are capped at the stock.
    /// </summary>
    private async Task MergeAsync(Cart source, Cart? target, CartOwner targetOwner, List<string>? notices, bool validate)
    {
        var now = timeProvider.GetUtcNow();
        var productIds = source.Items.Select(item => item.ProductId).ToList();
        var products = await dbContext.Products
            .AsNoTracking()
            .Where(product => productIds.Contains(product.Id))
            .Select(product => new ProductStock(product.Id, product.Name, product.IsActive, product.StockQuantity))
            .ToDictionaryAsync(product => product.Id);

        if (target is null)
        {
            // Nothing to merge with: the cart just changes owner (one UPDATE, the items stay as they are).
            source.UserId = targetOwner.UserId;
            source.GuestTokenHash = targetOwner.GuestTokenHash;
            source.UpdatedAtUtc = now;
            foreach (var item in source.Items.ToList())
            {
                var quantity = validate ? Reconcile(products.GetValueOrDefault(item.ProductId), item.Quantity, notices) : item.Quantity;
                if (quantity is null)
                {
                    source.Items.Remove(item);
                }
                else
                {
                    item.Quantity = quantity.Value;
                }
            }
        }
        else
        {
            foreach (var item in source.Items)
            {
                var existing = target.Items.SingleOrDefault(candidate => candidate.ProductId == item.ProductId);
                var combined = (existing?.Quantity ?? 0) + item.Quantity;
                var quantity = validate
                    ? Reconcile(products.GetValueOrDefault(item.ProductId), combined, notices)
                    : Math.Min(combined, CartRules.MaxQuantityPerLine);

                if (quantity is null)
                {
                    if (existing is not null)
                    {
                        target.Items.Remove(existing);
                    }
                }
                else if (existing is not null)
                {
                    existing.Quantity = quantity.Value;
                }
                else if (target.Items.Count < CartRules.MaxDistinctProducts)
                {
                    target.Items.Add(new CartItem { ProductId = item.ProductId, Quantity = quantity.Value, AddedAtUtc = item.AddedAtUtc });
                }
            }

            target.UpdatedAtUtc = now;
            dbContext.Carts.Remove(source);
        }

        await dbContext.SaveChangesAsync();
    }

    /// <summary>The quantity to keep after a merge, or null to drop the line.</summary>
    private static int? Reconcile(ProductStock? product, int desired, List<string>? notices)
    {
        if (product is null || !product.IsActive)
        {
            notices?.Add(product is null
                ? "A product in your cart is no longer available and was removed."
                : $"“{product.Name}” is no longer available and was removed from your cart.");
            return null;
        }

        if (product.StockQuantity == 0)
        {
            // Kept (and flagged as out of stock in the cart) in case it's restocked; checkout won't accept it meanwhile.
            notices?.Add($"“{product.Name}” is out of stock right now.");
            return Math.Min(desired, CartRules.MaxQuantityPerLine);
        }

        return CapToStock(product, desired, notices);
    }

    private static int CapToStock(ProductStock product, int desired, List<string>? notices)
    {
        var allowed = Math.Min(product.StockQuantity, CartRules.MaxQuantityPerLine);
        if (desired <= allowed)
        {
            return desired;
        }

        notices?.Add(product.StockQuantity <= CartRules.MaxQuantityPerLine
            ? $"Only {product.StockQuantity} of “{product.Name}” available, so your cart now has {allowed}."
            : $"You can order at most {CartRules.MaxQuantityPerLine} of “{product.Name}” at a time.");
        return allowed;
    }

    private async Task<CartResponse> BuildResponseAsync(CartOwner owner, IReadOnlyList<string> notices)
    {
        var lines = owner.IsNone ? [] : await CartsOf(owner)
            .SelectMany(cart => cart.Items)
            .OrderBy(item => item.Id)
            .Select(item => new CheckoutLineRequest(item.ProductId, item.Quantity))
            .ToListAsync();

        if (lines.Count == 0)
        {
            return new CartResponse([], 0, 0, 0, 0, "EGP", false, notices);
        }

        var quote = await pricingService.QuoteAsync(lines);
        return new CartResponse(
            quote.Lines,
            lines.Sum(line => line.Quantity),
            quote.Subtotal,
            quote.DiscountTotal,
            quote.Total,
            quote.CurrencyCode,
            quote.HasIssues,
            notices);
    }

    private IQueryable<Cart> CartsOf(CartOwner owner) => owner switch
    {
        { UserId: { } userId } => dbContext.Carts.Where(cart => cart.UserId == userId),
        { GuestTokenHash: { } hash } => dbContext.Carts.Where(cart => cart.GuestTokenHash == hash),
        // Never fall through to "GuestTokenHash IS NULL", which would match every customer's cart.
        _ => throw new InvalidOperationException("A cart owner is required."),
    };

    private Task<Cart?> LoadCartAsync(CartOwner owner) => CartsOf(owner).Include(cart => cart.Items).SingleOrDefaultAsync();

    private Task<ProductStock?> FindProductAsync(int productId) =>
        dbContext.Products
            .AsNoTracking()
            .Where(product => product.Id == productId)
            .Select(product => new ProductStock(product.Id, product.Name, product.IsActive, product.StockQuantity))
            .SingleOrDefaultAsync();

    private static void RequireOwner(CartOwner owner)
    {
        if (owner.IsNone)
        {
            throw new InvalidOperationException("A cart owner is required to change a cart.");
        }
    }

    /// <summary>
    /// Runs the work in a transaction, or inside the caller's transaction if there already is one (checkout).
    /// On SQLite, starting a transaction takes the database's write lock, so two quick "Add" clicks for the
    /// same cart run one after the other instead of both creating a cart.
    /// </summary>
    private async Task InTransactionAsync(Func<Task> work)
    {
        if (dbContext.Database.CurrentTransaction is not null)
        {
            await work();
            return;
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        await work();
        await transaction.CommitAsync();
    }
}
