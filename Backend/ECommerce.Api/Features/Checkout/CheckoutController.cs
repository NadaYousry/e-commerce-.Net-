using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Features.Checkout;

/// <summary>
/// Placing and paying for orders. Shopping is for customers: admins (and any future non-customer role) get 403,
/// not just a hidden button. The customer is always the one in the token, never an id from the request.
/// [ApiController] answers 400 automatically when the body fails its validation attributes.
/// </summary>
[ApiController]
[Route("api")]
[Authorize(Roles = AppRoles.Customer)]
public sealed class CheckoutController(ICheckoutService checkoutService) : ControllerBase
{
    // Creates the order from the customer's cart. For card payments the response may describe a FAILED payment
    // (the order stays Pending and can be paid again with POST /api/orders/{id}/payments).
    [HttpPost("checkout")]
    public async Task<ActionResult<OrderDetailsResponse>> Checkout([FromBody] CheckoutRequest request)
    {
        var order = await checkoutService.PlaceOrderAsync(User.GetUserId(), request);
        return CreatedAtAction(nameof(OrdersController.GetOrder), "Orders", new { id = order.Id }, order);
    }

    // GET /api/checkout/summary?country=EG : the cart's total with delivery to that country, all priced by the server.
    // The checkout page calls it whenever the customer picks (or changes) the country.
    [HttpGet("checkout/summary")]
    public async Task<ActionResult<CheckoutSummaryResponse>> GetSummary([FromQuery] string? country) =>
        string.IsNullOrWhiteSpace(country)
            ? throw new RequestValidationException("CountryCode", "Choose a delivery country.")
            : Ok(await checkoutService.GetSummaryAsync(User.GetUserId(), country));

    // Retries a failed card payment.
    [HttpPost("orders/{id:int}/payments")]
    public async Task<ActionResult<OrderDetailsResponse>> PayOrder(int id, [FromBody] PayOrderRequest request) =>
        Ok(await checkoutService.PayAsync(User.GetUserId(), id, request.Card));
}
