using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Features.Delivery;

/// <summary>The delivery price for one country and one order value.</summary>
public sealed record DeliveryQuote(
    string CountryCode,
    string CountryName,
    decimal Fee,
    decimal? FreeDeliveryThreshold,
    decimal AmountUntilFreeDelivery,
    string? DeliveryEstimate);

/// <summary>
/// Calculates delivery for an order. Checkout only depends on this interface, so new rules (by city, weight,
/// express delivery...) can be added as another implementation without touching checkout.
/// </summary>
public interface IDeliveryFeeCalculator
{
    /// <summary>Null when the store doesn't deliver to that country (unknown or inactive).</summary>
    Task<DeliveryQuote?> CalculateAsync(string countryCode, decimal merchandiseTotal);

    /// <summary>The countries a customer can choose at checkout.</summary>
    Task<IReadOnlyList<DeliveryCountryResponse>> GetCountriesAsync();
}

/// <summary>A selectable country. The fee is deliberately not included: it's quoted for the actual cart once chosen.</summary>
public sealed record DeliveryCountryResponse(string CountryCode, string Name, string? DeliveryEstimate);

/// <summary>Fee per country from the DeliveryCountries table, free above the country's threshold.</summary>
public sealed class CountryDeliveryFeeCalculator(ECommerceDbContext dbContext) : IDeliveryFeeCalculator
{
    public async Task<DeliveryQuote?> CalculateAsync(string countryCode, decimal merchandiseTotal)
    {
        var code = countryCode.Trim().ToUpperInvariant();
        var country = await dbContext.DeliveryCountries
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.CountryCode == code && candidate.IsActive);
        if (country is null)
        {
            return null;
        }

        var isFree = country.FreeDeliveryThreshold is { } threshold && merchandiseTotal >= threshold;
        var remaining = country.FreeDeliveryThreshold is { } limit && !isFree ? limit - merchandiseTotal : 0;
        return new DeliveryQuote(
            country.CountryCode,
            country.Name,
            isFree ? 0 : country.Fee,
            country.FreeDeliveryThreshold,
            remaining,
            country.DeliveryEstimate);
    }

    public async Task<IReadOnlyList<DeliveryCountryResponse>> GetCountriesAsync() =>
        await dbContext.DeliveryCountries
            .AsNoTracking()
            .Where(country => country.IsActive)
            .OrderBy(country => country.SortOrder)
            .ThenBy(country => country.Name)
            .Select(country => new DeliveryCountryResponse(country.CountryCode, country.Name, country.DeliveryEstimate))
            .ToListAsync();
}
