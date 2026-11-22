using Microsoft.Extensions.Options;

namespace ECommerce.Api.Infrastructure.BackgroundJobs;

/// <summary>A periodic housekeeping job (deleting abandoned guest carts, expired uploads...).</summary>
public interface IMaintenanceTask
{
    string Name { get; }
    Task RunAsync(CancellationToken cancellationToken);
}

public sealed class MaintenanceOptions
{
    /// <summary>Turned off in automated tests so background work never interferes with them.</summary>
    public bool Enabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = 60;
}

/// <summary>
/// A hosted service: ASP.NET Core starts it with the app and stops it on shutdown. Every interval it runs
/// all registered <see cref="IMaintenanceTask"/>s, each in its own DI scope (so each gets a fresh DbContext).
/// One failing task is logged and doesn't stop the others or the app.
/// </summary>
public sealed class MaintenanceWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<MaintenanceOptions> options,
    ILogger<MaintenanceWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, options.Value.IntervalMinutes)));
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        foreach (var task in scope.ServiceProvider.GetServices<IMaintenanceTask>())
        {
            try
            {
                await task.RunAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Maintenance task '{Task}' failed.", task.Name);
            }
        }
    }
}
