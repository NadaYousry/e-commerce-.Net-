namespace ECommerce.Api.Common;

/// <summary>
/// Shared validation patterns. Keep in sync with frontend/src/validation.js.
/// </summary>
public static class ValidationRules
{
    public const string EmailPattern = @"^[^\s@]+@[^\s@]+\.[^\s@]+$";
    public const string PhonePattern = @"^\+?\d[\d\s-]{6,19}$";

    /// <summary>
    /// 12 to 19 digits, optionally grouped by single spaces or dashes ("4242 4242 4242 4242", "4242-4242-...").
    /// No letters, no leading/trailing or doubled separators. The Luhn checksum is checked separately (CardValidator).
    /// </summary>
    public const string CardNumberPattern = @"^(?:\d[ -]?){11,18}\d$";
    public const int PasswordMinLength = 8;
}
