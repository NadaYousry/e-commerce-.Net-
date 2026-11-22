using System.Security.Claims;
using ECommerce.Api.Entities;
using ECommerce.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Controllers;

// Shopping is for customers: admins (and any future non-customer role) get 403 here, not just a hidden button.
// Every query below is scoped to the signed-in customer's id from the token.
[ApiController]
[Route("api")]
[Authorize(Roles = AppRoles.Customer)]
public sealed class CheckoutController(ICheckoutService checkoutService, IOrderService orderService) : ControllerBase
{
    // Creates the order. For card payments the response may describe a FAILED payment (the order stays
    // Pending and can be paid again with POST /api/orders/{id}/payments).
    [HttpPost("checkout")]
    public async Task<ActionResult<OrderDetailsResponse>> Checkout([FromBody] CheckoutRequest request)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var order = await checkoutService.PlaceOrderAsync(CurrentUserId(), request);
        return CreatedAtAction(nameof(GetOrder), new { id = order.Id }, order);
    }

    // GET /api/checkout/summary?country=EG : the cart's total with delivery to that country, all priced by the server.
    // The checkout page calls it whenever the customer picks (or changes) the country.
    [HttpGet("checkout/summary")]
    public async Task<ActionResult<CheckoutSummaryResponse>> GetSummary([FromQuery] string? country)
    {
        if (string.IsNullOrWhiteSpace(country))
        {
            throw new RequestValidationException("CountryCode", "Choose a delivery country.");
        }

        return Ok(await checkoutService.GetSummaryAsync(CurrentUserId(), country));
    }

    [HttpGet("orders")]
    public async Task<ActionResult<IReadOnlyList<OrderSummaryResponse>>> GetOrders() =>
        Ok(await orderService.ListForCustomerAsync(CurrentUserId()));

    [HttpGet("orders/{id:int}")]
    public async Task<ActionResult<OrderDetailsResponse>> GetOrder(int id) =>
        Ok(await orderService.GetForCustomerAsync(CurrentUserId(), id));

    // Retry a failed card payment.
    [HttpPost("orders/{id:int}/payments")]
    public async Task<ActionResult<OrderDetailsResponse>> PayOrder(int id, [FromBody] PayOrderRequest request)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        return Ok(await checkoutService.PayAsync(CurrentUserId(), id, request.Card));
    }

    [HttpPost("orders/{id:int}/cancel")]
    public async Task<ActionResult<OrderDetailsResponse>> CancelOrder(int id) =>
        Ok(await orderService.CancelByCustomerAsync(CurrentUserId(), id));

    private Guid CurrentUserId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new ForbiddenException("Your session is invalid. Please sign in again.");
}
