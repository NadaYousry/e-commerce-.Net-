using Microsoft.Extensions.Options;

namespace ECommerce.Api.Services;

/// <summary>
/// Where uploaded files live. The rest of the app only talks to this interface,
/// so swapping local disk for cloud storage (Azure Blob, S3...) means writing one new class.
/// </summary>
public interface IFileStorage
{
    /// <summary>Saves the stream and returns a storage key such as "products/3f2a....jpg".</summary>
    Task<string> SaveAsync(Stream content, string folder, string extension, CancellationToken cancellationToken = default);

    Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default);

    /// <summary>The URL (or path) the browser uses to load the file.</summary>
    string GetPublicUrl(string storageKey);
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

public sealed class LocalFileStorage(IOptions<FileStorageOptions> options, IWebHostEnvironment environment) : IFileStorage
{
    private readonly string _rootPath = options.Value.ResolveRootPath(environment.ContentRootPath);
    private readonly string _requestPath = options.Value.RequestPath.TrimEnd('/');

    public async Task<string> SaveAsync(Stream content, string folder, string extension, CancellationToken cancellationToken = default)
    {
        // The name is generated here; the uploaded file's original name is never used on disk.
        var storageKey = $"{folder}/{Guid.NewGuid():N}{extension}";
        var fullPath = GetSafeFullPath(storageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        await using var file = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write);
        await content.CopyToAsync(file, cancellationToken);
        return storageKey;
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

    public string GetPublicUrl(string storageKey) => $"{_requestPath}/{storageKey}";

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
