using ECommerce.Api.Infrastructure.BackgroundJobs;

namespace ECommerce.Api.Features.ProductImages;

/// <summary>Deletes images uploaded for products that were never created (and any stray temporary files).</summary>
public sealed class TemporaryUploadCleanupTask(ITemporaryUploadService uploads, ILogger<TemporaryUploadCleanupTask> logger) : IMaintenanceTask
{
    public string Name => "Temporary upload cleanup";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var deleted = await uploads.DeleteExpiredAsync(cancellationToken);
        if (deleted > 0)
        {
            logger.LogInformation("Deleted {Count} expired temporary upload(s).", deleted);
        }
    }
}
