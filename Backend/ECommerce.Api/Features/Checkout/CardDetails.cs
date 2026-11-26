using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ECommerce.Api.Common;

namespace ECommerce.Api.Features.Checkout;

/// <summary>
/// Card details for the mock gateway. A real integration would never send raw card numbers to this API:
/// the browser would hand them to the provider (Stripe, Paymob...) and send us only a token.
/// </summary>
public sealed record CardDetailsRequest
{
    [JsonConverter(typeof(RawStringConverter))]
    [Required(ErrorMessage = "Card number is required.")]
    [StringLength(23, ErrorMessage = "Card number is too long.")]
    [RegularExpression(ValidationRules.CardNumberPattern, ErrorMessage = "Enter a valid card number.")]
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

public static partial class CardValidator
{
    // The same pattern as the [RegularExpression] on CardDetailsRequest.Number and CARD_NUMBER_PATTERN in the
    // frontend. Checked here too because services can be called without going through HTTP model validation.
    [GeneratedRegex(ValidationRules.CardNumberPattern)]
    private static partial Regex CardNumber();

    /// <summary>Returns the digits-only card number, or throws a validation error naming the bad field.</summary>
    public static string Validate(CardDetailsRequest card, DateTimeOffset now)
    {
        var digits = new string(card.Number.Where(char.IsDigit).ToArray());
        var errors = new Dictionary<string, string[]>();

        if (!CardNumber().IsMatch(card.Number) || !PassesLuhn(digits))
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
