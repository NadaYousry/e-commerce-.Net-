using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ECommerce.Api.Infrastructure.Payments;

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
