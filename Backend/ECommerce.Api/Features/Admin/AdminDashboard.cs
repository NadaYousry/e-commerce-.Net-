using ECommerce.Api.Domain;
using ECommerce.Api.Features.Orders;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Features.Admin;

public sealed record StatusCount(OrderStatus Status, int Count);

public sealed record LowStockProduct(int Id, string Name, int StockQuantity);

public sealed record AdminStatsResponse(
    int ProductCount,
    int ActiveProductCount,
    int OutOfStockCount,
    int CategoryCount,
    int CustomerCount,
    int OrderCount,
    decimal Revenue,
    IReadOnlyList<StatusCount> OrdersByStatus,
    IReadOnlyList<LowStockProduct> LowStock,
    IReadOnlyList<OrderSummaryResponse> RecentOrders);

public interface IAdminDashboardService
{
    Task<AdminStatsResponse> GetStatsAsync();
}

/// <summary>Read-only numbers for the admin overview. Each is one small aggregate query.</summary>
public sealed class AdminDashboardService(ECommerceDbContext dbContext, IOrderService orderService) : IAdminDashboardService
{
    private const int LowStockLevel = 3;

    public async Task<AdminStatsResponse> GetStatsAsync()
    {
        var customerRoleId = await dbContext.Roles.Where(role => role.Name == AppRoles.Customer).Select(role => role.Id).SingleOrDefaultAsync();
        var byStatus = await dbContext.Orders
            .GroupBy(order => order.OrderStatus)
            .Select(group => new StatusCount(group.Key, group.Count()))
            .ToListAsync();

        // Revenue = orders whose payment succeeded (cards when paid, cash once delivered); refunds excluded.
        // SQLite can't SUM decimals stored as TEXT, so the (small) list of totals is summed in memory.
        var paidTotals = await dbContext.Orders
            .Where(order => order.PaymentStatus == PaymentStatus.Succeeded)
            .Select(order => order.Total)
            .ToListAsync();

        return new AdminStatsResponse(
            await dbContext.Products.CountAsync(),
            await dbContext.Products.CountAsync(product => product.IsActive),
            await dbContext.Products.CountAsync(product => product.IsActive && product.StockQuantity == 0),
            await dbContext.Categories.CountAsync(),
            await dbContext.UserRoles.CountAsync(link => link.RoleId == customerRoleId),
            byStatus.Sum(status => status.Count),
            paidTotals.Sum(),
            byStatus,
            await dbContext.Products
                .Where(product => product.IsActive && product.StockQuantity <= LowStockLevel)
                .OrderBy(product => product.StockQuantity)
                .ThenBy(product => product.Name)
                .Take(6)
                .Select(product => new LowStockProduct(product.Id, product.Name, product.StockQuantity))
                .ToListAsync(),
            await orderService.ListForAdminAsync(null, null, limit: 5));
    }
}

[ApiController]
[Route("api/admin/stats")]
[Authorize(Roles = AppRoles.Admin)]
public sealed class AdminStatsController(IAdminDashboardService dashboard) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<AdminStatsResponse>> GetStats() => Ok(await dashboard.GetStatsAsync());
}
