using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ECommerce.Api.Services;

/// <summary>
/// Card details for the mock gateway. A real integration would never send raw card numbers to this API:
/// the browser would hand them to the provider (Stripe, Paymob...) and send us only a token.
/// </summary>
public sealed record CardDetailsRequest
{
    [JsonConverter(typeof(RawStringConverter))]
    [Required(ErrorMessage = "Card number is required.")]
    [StringLength(23, ErrorMessage = "Card number is too long.")]
    public string Number { get; init; } = string.Empty;

    [Range(1, 12, ErrorMessage = "Expiry month must be between 1 and 12.")]
    public int ExpiryMonth { get; init; }

    [Range(2000, 2100, ErrorMessage = "Enter a valid expiry year.")]
    public int ExpiryYear { get; init; }

    [JsonConverter(typeof(RawStringConverter))]
    [Required(ErrorMessage = "Security code is required.")]
    [RegularExpression(@"^\d{3,4}$", ErrorMessage = "Security code must be 3 or 4 digits.")]
    public string Cvc { get; init; } = string.Empty;

    [Required(ErrorMessage = "Name on card is required.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Name on card must be between 2 and 100 characters.")]
    public string HolderName { get; init; } = string.Empty;
}

/// <param name="IdempotencyKey">
/// Unique per payment attempt. Real gateways (Stripe, Paymob...) accept such a key and never charge the same key
/// twice, so a retried network call can't double-charge. The mock ignores it.
/// </param>
public sealed record PaymentCharge(decimal Amount, string CurrencyCode, string CardNumber, int ExpiryMonth, int ExpiryYear, string Cvc, string IdempotencyKey);

public sealed record PaymentGatewayResult(bool Succeeded, string? FailureReason, string? Reference);

/// <summary>The only place that talks to a payment provider. Swap the implementation to go live.</summary>
public interface IPaymentGateway
{
    Task<PaymentGatewayResult> ChargeAsync(PaymentCharge charge, CancellationToken cancellationToken = default);
}

/// <summary>
/// Simulated gateway driven by test card numbers (like real providers' sandboxes):
/// any valid number succeeds except the decline cards listed in <see cref="DeclineCards"/>.
/// </summary>
public sealed class MockPaymentGateway : IPaymentGateway
{
    public static readonly IReadOnlyDictionary<string, string> DeclineCards = new Dictionary<string, string>
    {
        ["4000000000000002"] = "Your card was declined by the bank.",
        ["4000000000009995"] = "Your card has insufficient funds.",
        ["4000000000000069"] = "Your card has expired according to the bank.",
        ["4000000000000119"] = "The payment processor had an error. Please try again.",
    };

    public Task<PaymentGatewayResult> ChargeAsync(PaymentCharge charge, CancellationToken cancellationToken = default)
    {
        var result = DeclineCards.TryGetValue(charge.CardNumber, out var reason)
            ? new PaymentGatewayResult(false, reason, null)
            : new PaymentGatewayResult(true, null, $"mock_{Guid.NewGuid():N}"[..21]);
        return Task.FromResult(result);
    }
}

public sealed class PaymentOptions
{
    /// <summary>The mock gateway accepts fake cards, so it must be switched on explicitly (Development does).</summary>
    public bool MockGatewayEnabled { get; set; }

    /// <summary>
    /// An attempt still "Pending" after this long means the server stopped mid-payment (crash, restart).
    /// It is then marked Failed so the customer can try again instead of being blocked forever.
    /// </summary>
    public int PendingAttemptTimeoutMinutes { get; set; } = 10;
}

public static class CardValidator
{
    /// <summary>Returns the digits-only card number, or throws a validation error naming the bad field.</summary>
    public static string Validate(CardDetailsRequest card, DateTimeOffset now)
    {
        var digits = new string(card.Number.Where(char.IsDigit).ToArray());
        var errors = new Dictionary<string, string[]>();

        if (card.Number.Any(c => !char.IsDigit(c) && c != ' ' && c != '-') || digits.Length is < 12 or > 19 || !PassesLuhn(digits))
        {
            errors["Card.Number"] = ["Enter a valid card number."];
        }

        // Range-check first so the DateTime is only built from valid parts. A card is valid through its expiry month.
        if (card.ExpiryMonth is < 1 or > 12
            || card.ExpiryYear is < 2000 or > 2100
            || new DateTime(card.ExpiryYear, card.ExpiryMonth, 1).AddMonths(1) <= now.UtcDateTime)
        {
            errors["Card.ExpiryMonth"] = ["This card has expired."];
        }

        if (errors.Count > 0)
        {
            throw new RequestValidationException(errors);
        }

        return digits;
    }

    // The checksum every real card number satisfies; catches most typos before contacting the gateway.
    private static bool PassesLuhn(string digits)
    {
        var sum = 0;
        var doubleIt = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var digit = digits[i] - '0';
            if (doubleIt)
            {
                digit *= 2;
                if (digit > 9) digit -= 9;
            }

            sum += digit;
            doubleIt = !doubleIt;
        }

        return sum % 10 == 0;
    }
}
