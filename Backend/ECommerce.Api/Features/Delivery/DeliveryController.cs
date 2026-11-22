using ECommerce.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Features.Delivery;

/// <summary>Public: the countries the store delivers to (for the checkout's country picker).</summary>
[ApiController]
[Route("api/delivery")]
public sealed class DeliveryController(IDeliveryFeeCalculator deliveryFeeCalculator) : ControllerBase
{
    [HttpGet("countries")]
    public async Task<ActionResult<IReadOnlyList<DeliveryCountryResponse>>> GetCountries() =>
        Ok(await deliveryFeeCalculator.GetCountriesAsync());
}
