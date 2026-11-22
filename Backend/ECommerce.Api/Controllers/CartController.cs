using ECommerce.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Controllers;

/// <summary>
/// The cart itself lives in the browser (so guests can shop). This endpoint gives the cart and
/// checkout pages authoritative prices, discounts, stock problems and totals from the database.
/// </summary>
[ApiController]
[Route("api/cart")]
public sealed class CartController(IOrderPricingService pricingService) : ControllerBase
{
    [HttpPost("quote")]
    public async Task<ActionResult<CartQuoteResponse>> Quote([FromBody] CartQuoteRequest request)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        return Ok(await pricingService.QuoteAsync(request.Items));
    }
}
