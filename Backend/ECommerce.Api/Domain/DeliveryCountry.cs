namespace ECommerce.Api.Domain;

/// <summary>
/// A country the store delivers to, with its delivery fee. Stored in the database (seeded by a migration) so
/// fees can change without a redeploy. Orders keep a copy of the fee they were charged, so changing a fee
/// here never changes existing orders.
/// </summary>
public sealed class DeliveryCountry
{
    /// <summary>ISO 3166-1 alpha-2 code, e.g. "EG". The primary key.</summary>
    public required string CountryCode { get; set; }
    public required string Name { get; set; }
    public decimal Fee { get; set; }

    /// <summary>Orders worth at least this much (after discounts) ship free. Null: never free.</summary>
    public decimal? FreeDeliveryThreshold { get; set; }

    /// <summary>Shown to the customer, e.g. "2–5 business days".</summary>
    public string? DeliveryEstimate { get; set; }

    /// <summary>Inactive countries can't be chosen at checkout (delivery paused or not offered).</summary>
    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; }

    /// <summary>The countries created by the DeliveryCountries migration.</summary>
    public static readonly DeliveryCountry[] Seed =
    [
        new() { CountryCode = "EG", Name = "Egypt", Fee = 75m, FreeDeliveryThreshold = 3000m, DeliveryEstimate = "2–5 business days", SortOrder = 0 },
        new() { CountryCode = "SA", Name = "Saudi Arabia", Fee = 450m, FreeDeliveryThreshold = 15000m, DeliveryEstimate = "5–8 business days", SortOrder = 1 },
        new() { CountryCode = "AE", Name = "United Arab Emirates", Fee = 450m, FreeDeliveryThreshold = 15000m, DeliveryEstimate = "5–8 business days", SortOrder = 2 },
        new() { CountryCode = "KW", Name = "Kuwait", Fee = 500m, DeliveryEstimate = "6–9 business days", SortOrder = 3 },
        new() { CountryCode = "QA", Name = "Qatar", Fee = 500m, DeliveryEstimate = "6–9 business days", SortOrder = 4 },
        new() { CountryCode = "JO", Name = "Jordan", Fee = 350m, DeliveryEstimate = "4–7 business days", SortOrder = 5 },
    ];
}
