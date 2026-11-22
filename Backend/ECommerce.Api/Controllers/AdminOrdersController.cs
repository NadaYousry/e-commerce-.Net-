using System.Security.Claims;
using ECommerce.Api.Data;
using ECommerce.Api.Entities;
using ECommerce.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Controllers;

[ApiController]
[Route("api/admin/orders")]
[Authorize(Roles = AppRoles.Admin)]
public sealed class AdminOrdersController(IOrderService orderService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<OrderSummaryResponse>>> GetOrders([FromQuery] OrderStatus? status, [FromQuery] string? search) =>
        Ok(await orderService.ListForAdminAsync(status, search));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderDetailsResponse>> GetOrder(int id) =>
        Ok(await orderService.GetForAdminAsync(id));

    // Allowed transitions are validated by OrderStatusRules; the response lists the next allowed statuses.
    [HttpPut("{id:int}/status")]
    public async Task<ActionResult<OrderDetailsResponse>> UpdateStatus(int id, [FromBody] UpdateOrderStatusRequest request)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var adminId = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed) ? parsed : (Guid?)null;
        return Ok(await orderService.UpdateStatusByAdminAsync(adminId ?? Guid.Empty, id, request.Status));
    }
}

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

[ApiController]
[Route("api/admin/stats")]
[Authorize(Roles = AppRoles.Admin)]
public sealed class AdminStatsController(ECommerceDbContext dbContext, IOrderService orderService) : ControllerBase
{
    // Read-only counts for the dashboard overview. Each is one small aggregate query.
    [HttpGet]
    public async Task<ActionResult<AdminStatsResponse>> GetStats()
    {
        var customerRoleId = await dbContext.Roles.Where(role => role.Name == AppRoles.Customer).Select(role => role.Id).SingleOrDefaultAsync();
        var byStatus = await dbContext.Orders
            .GroupBy(order => order.OrderStatus)
            .Select(group => new StatusCount(group.Key, group.Count()))
            .ToListAsync();

        // Revenue = orders whose payment succeeded (cards when paid, cash once delivered); refunds excluded.
        // SQLite can't SUM decimals stored as TEXT, so the (small) list of totals is summed in memory.
        var paidTotals = await dbContext.Orders
            .Where(order => order.Payments.Any(payment => payment.PaymentStatus == PaymentStatus.Succeeded))
            .Select(order => order.Total)
            .ToListAsync();

        var recent = await orderService.ListForAdminAsync(null, null, limit: 5);

        return Ok(new AdminStatsResponse(
            await dbContext.Products.CountAsync(),
            await dbContext.Products.CountAsync(product => product.IsActive),
            await dbContext.Products.CountAsync(product => product.IsActive && product.StockQuantity == 0),
            await dbContext.Categories.CountAsync(),
            await dbContext.UserRoles.CountAsync(link => link.RoleId == customerRoleId),
            byStatus.Sum(status => status.Count),
            paidTotals.Sum(),
            byStatus,
            await dbContext.Products
                .Where(product => product.IsActive && product.StockQuantity <= 3)
                .OrderBy(product => product.StockQuantity)
                .ThenBy(product => product.Name)
                .Take(6)
                .Select(product => new LowStockProduct(product.Id, product.Name, product.StockQuantity))
                .ToListAsync(),
            recent));
    }
}
