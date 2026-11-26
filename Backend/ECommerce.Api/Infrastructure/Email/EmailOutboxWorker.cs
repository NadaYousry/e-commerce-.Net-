using ECommerce.Api.Domain;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Infrastructure.Email;

/// <summary>Sends queued emails and records the outcome of each attempt.</summary>
public sealed class EmailOutboxProcessor(
    ECommerceDbContext dbContext,
    IEmailSender sender,
    IOptions<EmailOptions> options,
    TimeProvider timeProvider,
    ILogger<EmailOutboxProcessor> logger)
{
    /// <summary>Sends one batch of due messages. Returns how many were sent.</summary>
    public async Task<int> SendDueAsync(CancellationToken cancellationToken = default)
    {
        // options comming from appsettings.json, e.g. Outbox:BatchSize = 10, Outbox:MaxAttempts = 5, Outbox:PollIntervalSeconds = 30
        var settings = options.Value.Outbox;
        var now = timeProvider.GetUtcNow();
        var due = await dbContext.EmailOutbox
            .Where(message => message.Status == EmailStatus.Pending && message.NextAttemptAtUtc <= now)
            .OrderBy(message => message.Id)
            .Take(settings.BatchSize)
            .ToListAsync(cancellationToken);

        var sent = 0;
        foreach (var message in due)
        {
            message.Attempts++;
            try
            {
                await sender.SendAsync(new EmailMessage(message.ToAddress, message.ToName, message.Subject, message.HtmlBody, message.TextBody), cancellationToken);
                message.Status = EmailStatus.Sent;
                message.SentAtUtc = timeProvider.GetUtcNow();
                message.LastError = null;
                sent++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Wait longer after each failure: 1, 2, 4, 8... minutes. Give up after MaxAttempts.
                message.LastError = exception.Message.Length > 1000 ? exception.Message[..1000] : exception.Message;
                if (message.Attempts >= settings.MaxAttempts)
                {
                    message.Status = EmailStatus.Failed;
                    logger.LogError(exception, "Email {MessageId} ({Type}) failed {Attempts} times and won't be retried.", message.Id, message.Type, message.Attempts);
                }
                else
                {
                    message.NextAttemptAtUtc = timeProvider.GetUtcNow().AddMinutes(Math.Pow(2, message.Attempts - 1));
                    logger.LogWarning(exception, "Email {MessageId} ({Type}) could not be sent; will retry.", message.Id, message.Type);
                }
            }

            // Saved after every message, so a crash mid-batch re-sends at most the one in progress.
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return sent;
    }
}

/// <summary>
/// Hosted service that checks the outbox every few seconds. Runs only when Email:Enabled is true.
/// Each round uses a new DI scope, so it gets a fresh DbContext.
/// </summary>
public sealed class EmailOutboxWorker(IServiceScopeFactory scopeFactory, IOptions<EmailOptions> options, ILogger<EmailOutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            logger.LogInformation("Email sending is disabled (Email:Enabled = false). Emails are queued but not sent.");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, options.Value.Outbox.PollIntervalSeconds)));
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<EmailOutboxProcessor>().SendDueAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "The email outbox worker failed; it will try again.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
