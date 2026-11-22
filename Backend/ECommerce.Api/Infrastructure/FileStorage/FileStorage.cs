using Microsoft.Extensions.Options;

namespace ECommerce.Api.Infrastructure.FileStorage;

public sealed record StoredFile(string StorageKey, DateTimeOffset LastModifiedUtc);

/// <summary>
/// Where uploaded files live. The rest of the app only talks to this interface,
/// so swapping local disk for cloud storage (Azure Blob, S3...) means writing one new class.
/// </summary>
public interface IFileStorage
{
    /// <summary>Saves the stream and returns a storage key such as "products/3f2a....jpg".</summary>
    Task<string> SaveAsync(Stream content, string folder, string extension, CancellationToken cancellationToken = default);

    /// <summary>Copies a stored file into another folder under a new generated name. Returns the new key.</summary>
    Task<string> CopyAsync(string sourceKey, string destinationFolder, CancellationToken cancellationToken = default);

    Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default);

    /// <summary>Every file in a folder (used by cleanup jobs to find leftovers).</summary>
    Task<IReadOnlyList<StoredFile>> ListAsync(string folder, CancellationToken cancellationToken = default);

    /// <summary>The URL (or path) the browser uses to load the file.</summary>
    string GetPublicUrl(string storageKey);
}

/// <summary>Storage folder names. Only <see cref="Products"/> is served to browsers.</summary>
public static class StorageFolders
{
    public const string Products = "products";

    /// <summary>Images uploaded before their product exists. Never served publicly; deleted when they expire.</summary>
    public const string Temporary = "temp";
}

public sealed class FileStorageOptions
{
    /// <summary>Folder for uploaded files; a relative path is resolved against the API's content root.</summary>
    public string RootPath { get; set; } = "uploads";

    /// <summary>URL prefix the files are served from.</summary>
    public string RequestPath { get; set; } = "/uploads";

    public string ResolveRootPath(string contentRootPath) =>
        Path.GetFullPath(Path.IsPathRooted(RootPath) ? RootPath : Path.Combine(contentRootPath, RootPath));
}

/// <summary>
/// Files can't take part in a database transaction. This records the files written during one, so they can be
/// deleted if the database change fails (<see cref="RollbackAsync"/>), and the files that may only be deleted
/// once it has succeeded (<see cref="CommitAsync"/>). The rule it enforces: a saved database row never points
/// to a missing file. The worst case is a leftover file, which a cleanup job removes later.
/// </summary>
public sealed class FileChangeSet(IFileStorage storage, ILogger? logger = null)
{
    private readonly List<string> _created = [];
    private readonly List<string> _deleteAfterCommit = [];

    public void Created(string storageKey) => _created.Add(storageKey);

    public void DeleteAfterCommit(string storageKey) => _deleteAfterCommit.Add(storageKey);

    /// <summary>The database change failed: remove the files it would have used.</summary>
    public Task RollbackAsync() => DeleteQuietlyAsync(_created);

    /// <summary>The database change succeeded: remove files nothing refers to any more.</summary>
    public Task CommitAsync() => DeleteQuietlyAsync(_deleteAfterCommit);

    // Best effort: a file that can't be deleted now is picked up by the cleanup job.
    private async Task DeleteQuietlyAsync(IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            try
            {
                await storage.DeleteAsync(key, CancellationToken.None);
            }
            catch (Exception exception)
            {
                logger?.LogWarning(exception, "Could not delete stored file {StorageKey}.", key);
            }
        }
    }
}

public sealed class LocalFileStorage(IOptions<FileStorageOptions> options, IWebHostEnvironment environment) : IFileStorage
{
    private readonly string _rootPath = options.Value.ResolveRootPath(environment.ContentRootPath);
    private readonly string _requestPath = options.Value.RequestPath.TrimEnd('/');

    public async Task<string> SaveAsync(Stream content, string folder, string extension, CancellationToken cancellationToken = default)
    {
        // The name is generated here; the uploaded file's original name is never used on disk.
        var storageKey = NewKey(folder, extension);
        var fullPath = GetSafeFullPath(storageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        await using var file = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write);
        await content.CopyToAsync(file, cancellationToken);
        return storageKey;
    }

    public async Task<string> CopyAsync(string sourceKey, string destinationFolder, CancellationToken cancellationToken = default)
    {
        var sourcePath = GetSafeFullPath(sourceKey);
        await using var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read);
        return await SaveAsync(source, destinationFolder, Path.GetExtension(sourceKey), cancellationToken);
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        var fullPath = GetSafeFullPath(storageKey);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<StoredFile>> ListAsync(string folder, CancellationToken cancellationToken = default)
    {
        var directory = GetSafeFullPath($"{folder}/placeholder");
        directory = Path.GetDirectoryName(directory)!;
        IReadOnlyList<StoredFile> files = Directory.Exists(directory)
            ? new DirectoryInfo(directory).EnumerateFiles()
                .Select(file => new StoredFile($"{folder}/{file.Name}", new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero)))
                .ToList()
            : [];
        return Task.FromResult(files);
    }

    public string GetPublicUrl(string storageKey) => $"{_requestPath}/{storageKey}";

    private static string NewKey(string folder, string extension) => $"{folder}/{Guid.NewGuid():N}{extension}";

    // Guards against a key like "../../appsettings.json" escaping the uploads folder.
    private string GetSafeFullPath(string storageKey)
    {
        var fullPath = Path.GetFullPath(Path.Combine(_rootPath, storageKey));
        if (!fullPath.StartsWith(_rootPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Invalid storage key.");
        }

        return fullPath;
    }
}
