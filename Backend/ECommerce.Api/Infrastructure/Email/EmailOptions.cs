using MailKit.Security;

namespace ECommerce.Api.Infrastructure.Email;

/// <summary>
/// The "Email" section of appsettings. Credentials never go in appsettings.json: set them with user-secrets
/// (dotnet user-secrets set "Email:Smtp:Password" "...") or environment variables (Email__Smtp__Password).
/// </summary>
public sealed class EmailOptions
{
    /// <summary>
    /// Whether the background worker sends queued emails. Emails are always queued (so nothing is lost);
    /// with this off they simply wait in the outbox until it's turned on.
    /// </summary>
    public bool Enabled { get; set; }

    public string FromAddress { get; set; } = "no-reply@atelier.local";
    public string FromName { get; set; } = "Atelier";
    public string StoreName { get; set; } = "Atelier";

    /// <summary>The storefront's address, used for links in emails.</summary>
    public string StorefrontUrl { get; set; } = "http://localhost:5173";

    public SmtpOptions Smtp { get; set; } = new();
    public OutboxOptions Outbox { get; set; } = new();
}

public sealed class SmtpOptions
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 1025;
    public string? UserName { get; set; }
    public string? Password { get; set; }

    /// <summary>None for Mailpit on localhost; StartTls or SslOnConnect for a real provider.</summary>
    public SecureSocketOptions Security { get; set; } = SecureSocketOptions.Auto;
}

public sealed class OutboxOptions
{
    public int PollIntervalSeconds { get; set; } = 10;
    public int BatchSize { get; set; } = 20;

    /// <summary>After this many failed attempts a message is marked Failed and no longer retried.</summary>
    public int MaxAttempts { get; set; } = 6;
}
