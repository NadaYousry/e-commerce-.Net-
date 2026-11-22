using Microsoft.Extensions.Options;

namespace ECommerce.Api.Services;

public sealed class DeliveryOptions
{
    public decimal FlatFee { get; set; } = 75m;

    /// <summary>Orders worth at least this much (after discounts) ship free. Null turns free delivery off.</summary>
    public decimal? FreeDeliveryThreshold { get; set; } = 3000m;
}

public sealed record DeliveryQuote(decimal Fee, decimal? FreeDeliveryThreshold, decimal AmountUntilFreeDelivery);

/// <summary>
/// Calculates delivery for an order. New rules (by city, weight, express...) can be added as
/// another implementation without touching checkout.
/// </summary>
public interface IDeliveryFeeCalculator
{
    DeliveryQuote Calculate(decimal merchandiseTotal);
}

public sealed class FlatRateDeliveryFeeCalculator(IOptions<DeliveryOptions> options) : IDeliveryFeeCalculator
{
    public DeliveryQuote Calculate(decimal merchandiseTotal)
    {
        var settings = options.Value;
        if (merchandiseTotal <= 0)
        {
            return new DeliveryQuote(0, settings.FreeDeliveryThreshold, 0);
        }

        if (settings.FreeDeliveryThreshold is { } threshold && merchandiseTotal >= threshold)
        {
            return new DeliveryQuote(0, threshold, 0);
        }

        var remaining = settings.FreeDeliveryThreshold is { } t ? t - merchandiseTotal : 0;
        return new DeliveryQuote(settings.FlatFee, settings.FreeDeliveryThreshold, remaining);
    }
}
