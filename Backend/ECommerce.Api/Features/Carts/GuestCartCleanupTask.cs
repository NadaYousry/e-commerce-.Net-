using ECommerce.Api.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Features.Carts;

/// <summary>Deletes guest carts nobody has changed for <see cref="CartOptions.GuestCartLifetimeDays"/> days (their cookie has expired too).</summary>
public sealed class GuestCartCleanupTask(
    ICartService cartService,
    IOptions<CartOptions> options,
    TimeProvider timeProvider,
    ILogger<GuestCartCleanupTask> logger) : IMaintenanceTask
{
    public string Name => "Guest cart cleanup";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow().AddDays(-options.Value.GuestCartLifetimeDays);
        var deleted = await cartService.DeleteAbandonedGuestCartsAsync(cutoff, cancellationToken);
        if (deleted > 0)
        {
            logger.LogInformation("Deleted {Count} abandoned guest cart(s).", deleted);
        }
    }
}
