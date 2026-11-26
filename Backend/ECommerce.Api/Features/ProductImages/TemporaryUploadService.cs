using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Infrastructure.FileStorage;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Features.ProductImages;

/// <summary>An uploaded image waiting to be attached to a product.</summary>
public sealed record TemporaryUploadResponse(Guid Id, string FileName, long SizeBytes, string ContentType, DateTimeOffset ExpiresAtUtc);

public interface ITemporaryUploadService
{
    /// <summary>Validates and stores images in private temporary storage. Returns ids to send with "Create product".</summary>
    Task<IReadOnlyList<TemporaryUploadResponse>> UploadAsync(Guid userId, IReadOnlyList<IFormFile> files, CancellationToken cancellationToken = default);

    /// <summary>Removes an upload the admin changed their mind about. Only the uploader can remove it.</summary>
    Task DeleteAsync(Guid userId, Guid uploadId);
    // expired uploads are automatically removed by a background job, so the admin doesn't have to worry about it.
    /// <summary>Deletes expired uploads and any stray temporary files. Returns how many files were removed.</summary>
    Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default);
}

public sealed class TemporaryUploadService(
    ECommerceDbContext dbContext,
    IFileStorage fileStorage,
    IOptions<ImageUploadOptions> uploadOptions,
    TimeProvider timeProvider) : ITemporaryUploadService
{
    private readonly ImageUploadOptions _options = uploadOptions.Value;

    public async Task<IReadOnlyList<TemporaryUploadResponse>> UploadAsync(Guid userId, IReadOnlyList<IFormFile> files, CancellationToken cancellationToken = default)
    {
        if (files.Count == 0)
        {
            throw new RequestValidationException("Files", "Choose at least one image to upload.");
        }

        if (files.Count > _options.MaxFilesPerUpload)
        {
            throw new RequestValidationException("Files", $"You can upload up to {_options.MaxFilesPerUpload} images at a time.");
        }

        var now = timeProvider.GetUtcNow();
        var pending = await dbContext.TemporaryUploads.CountAsync(upload => upload.UploadedByUserId == userId && upload.ExpiresAtUtc > now, cancellationToken);
        if (pending + files.Count > _options.MaxPendingUploadsPerUser)
        {
            throw new RequestValidationException("Files", "You have too many unsaved uploads. Save the product or remove some images first.");
        }

        // Validate every file (extension, content type, size and the file's real signature) before saving any.
        var extensions = new List<string>();
        var errors = new List<string>();
        foreach (var file in files)
        {
            var (extension, error) = await ImageUploadValidator.ValidateAsync(file, _options);
            if (error is null)
            {
                extensions.Add(extension!);
            }
            else
            {
                errors.Add(error);
            }
        }

        if (errors.Count > 0)
        {
            throw new RequestValidationException(new Dictionary<string, string[]> { ["Files"] = errors.ToArray() });
        }

        var uploads = new List<TemporaryUpload>();
        var saved = new FileChangeSet(fileStorage);
        try
        {
            for (var index = 0; index < files.Count; index++)
            {
                await using var stream = files[index].OpenReadStream();
                var key = await fileStorage.SaveAsync(stream, StorageFolders.Temporary, extensions[index], cancellationToken);
                saved.Created(key);
                uploads.Add(new TemporaryUpload
                {
                    Id = Guid.NewGuid(),
                    UploadedByUserId = userId,
                    StorageKey = key,
                    ContentType = ImageUploadValidator.ContentTypeFor(extensions[index]),
                    SizeBytes = files[index].Length,
                    OriginalFileName = DisplayName(files[index].FileName),
                    CreatedAtUtc = now,
                    // The expiration is stored in the database so the cleanup job can find expired uploads without reading the file system.
                    ExpiresAtUtc = now.AddHours(_options.TemporaryUploadLifetimeHours),
                });
            }

            dbContext.TemporaryUploads.AddRange(uploads);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Don't leave files behind for rows that were never saved.
            await saved.RollbackAsync();
            throw;
        }

        return uploads.Select(upload => new TemporaryUploadResponse(upload.Id, upload.OriginalFileName, upload.SizeBytes, upload.ContentType, upload.ExpiresAtUtc)).ToList();
    }

    public async Task DeleteAsync(Guid userId, Guid uploadId)
    {
        // Filtering by uploader means another admin's upload id simply isn't found.
        var upload = await dbContext.TemporaryUploads.SingleOrDefaultAsync(candidate => candidate.Id == uploadId && candidate.UploadedByUserId == userId)
            ?? throw new NotFoundException("Upload not found. It may have expired or already been used.");

        dbContext.TemporaryUploads.Remove(upload);
        await dbContext.SaveChangesAsync();
        await fileStorage.DeleteAsync(upload.StorageKey);
    }

    public async Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();

        // Stray files with no row at all (e.g. the app stopped between writing the file and saving its row,
        // or a product was created but deleting the temporary copy failed). Collected before any row is
        // removed, so an expired upload's file isn't mistaken for a stray as well.
        var known = (await dbContext.TemporaryUploads.Select(upload => upload.StorageKey).ToListAsync(cancellationToken)).ToHashSet();
        var cutoff = now.AddHours(-_options.TemporaryUploadLifetimeHours);
        var strays = (await fileStorage.ListAsync(StorageFolders.Temporary, cancellationToken))
            .Where(file => !known.Contains(file.StorageKey) && file.LastModifiedUtc < cutoff)
            .ToList();

        var expired = await dbContext.TemporaryUploads.Where(upload => upload.ExpiresAtUtc <= now).ToListAsync(cancellationToken);
        dbContext.TemporaryUploads.RemoveRange(expired);
        await dbContext.SaveChangesAsync(cancellationToken);

        // Rows first, then files: a crash in between leaves only files, which the stray sweep removes next time.
        var files = new FileChangeSet(fileStorage);
        expired.ForEach(upload => files.DeleteAfterCommit(upload.StorageKey));
        strays.ForEach(file => files.DeleteAfterCommit(file.StorageKey));
        await files.CommitAsync();
        return expired.Count + strays.Count;
    }

    // Keeps only the file name (no folders) and printable characters. It's shown to the admin, never used as a path.
    private static string DisplayName(string fileName)
    {
        var name = Path.GetFileName(fileName.Replace('\\', '/'));
        name = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (name.Length == 0)
        {
            name = "image";
        }

        return name.Length <= 120 ? name : name[..120];
    }
}
