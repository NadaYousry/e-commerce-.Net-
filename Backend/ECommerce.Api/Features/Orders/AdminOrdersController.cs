using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Features.Orders;

[ApiController]
[Route("api/admin/orders")]
[Authorize(Roles = AppRoles.OrderManagers)]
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
    public async Task<ActionResult<OrderDetailsResponse>> UpdateStatus(int id, [FromBody] UpdateOrderStatusRequest request) =>
        Ok(await orderService.UpdateStatusByAdminAsync(User.GetUserId(), id, request.Status));
}
