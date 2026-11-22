namespace ECommerce.Api.Domain;

public enum EmailStatus
{
    Pending,
    Sent,
    Failed,
}

/// <summary>
/// An email waiting to be sent (the "transactional outbox" pattern).
/// It is inserted in the SAME database transaction as the change it reports (registration, order, cancellation):
///  - if that change is rolled back, the email disappears with it, so no email describes something that didn't happen;
///  - if it commits, the email is guaranteed to exist, even if the mail server is down right now.
/// A background worker sends it later and retries on failure. The business operation never waits for SMTP.
/// </summary>
public sealed class EmailOutboxMessage
{
    public int Id { get; set; }

    /// <summary>e.g. "OrderConfirmation". For logs and the admin's eyes.</summary>
    public required string Type { get; set; }

    /// <summary>
    /// Unique per real-world event, e.g. "order-confirmation:42". A unique index makes a retried operation
    /// unable to queue the same email twice.
    /// </summary>
    public required string DeduplicationKey { get; set; }

    public required string ToAddress { get; set; }
    public string? ToName { get; set; }
    public required string Subject { get; set; }
    public required string HtmlBody { get; set; }
    public required string TextBody { get; set; }

    public EmailStatus Status { get; set; } = EmailStatus.Pending;
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAtUtc { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? SentAtUtc { get; set; }
}
