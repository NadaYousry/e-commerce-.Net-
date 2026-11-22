using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Features.Orders;

/// <summary>A customer's own orders. Every query is scoped to the signed-in customer's id from the token.</summary>
[ApiController]
[Route("api/orders")]
[Authorize(Roles = AppRoles.Customer)]
public sealed class OrdersController(IOrderService orderService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<OrderSummaryResponse>>> GetOrders() =>
        Ok(await orderService.ListForCustomerAsync(User.GetUserId()));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderDetailsResponse>> GetOrder(int id) =>
        Ok(await orderService.GetForCustomerAsync(User.GetUserId(), id));

    [HttpPost("{id:int}/cancel")]
    public async Task<ActionResult<OrderDetailsResponse>> CancelOrder(int id) =>
        Ok(await orderService.CancelByCustomerAsync(User.GetUserId(), id));
}
