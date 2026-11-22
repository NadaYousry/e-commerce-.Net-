namespace ECommerce.Api.Features.ProductImages;

public sealed class ImageUploadOptions
{
    public long MaxFileSizeBytes { get; set; } = 5 * 1024 * 1024;
    public int MaxFilesPerUpload { get; set; } = 5;
    public int MaxImagesPerProduct { get; set; } = 10;

    /// <summary>Images uploaded for a product that is never created are deleted after this long.</summary>
    public int TemporaryUploadLifetimeHours { get; set; } = 24;

    /// <summary>Caps unsaved uploads per admin, so the temporary folder can't be filled up.</summary>
    public int MaxPendingUploadsPerUser { get; set; } = 30;
}

/// <summary>
/// Checks an uploaded image three ways: extension, declared content type, and the file's first bytes.
/// The first bytes (the "file signature") are what really identify a format. A renamed .exe fails here
/// even if it is called photo.jpg and claims to be image/jpeg.
/// </summary>
public static class ImageUploadValidator
{
    private sealed record ImageFormat(string Extension, string[] ContentTypes, Func<byte[], bool> MatchesSignature);

    private static readonly ImageFormat[] Formats =
    [
        new(".jpg", ["image/jpeg"], header => header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF),
        new(".png", ["image/png"], header => header.Length >= 8 && header.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })),
        new(".webp", ["image/webp"], header => header.Length >= 12
            && header.AsSpan(0, 4).SequenceEqual("RIFF"u8)
            && header.AsSpan(8, 4).SequenceEqual("WEBP"u8)),
    ];

    public const string AllowedTypesText = "JPG, PNG or WebP";

    /// <summary>The content type matching a validated extension (from the file's signature, not the browser's claim).</summary>
    public static string ContentTypeFor(string extension) => Formats.Single(format => format.Extension == extension).ContentTypes[0];

    /// <summary>Returns the normalized extension to save the file with, or an error message.</summary>
    public static async Task<(string? Extension, string? Error)> ValidateAsync(IFormFile file, ImageUploadOptions options)
    {
        if (file.Length == 0)
        {
            return (null, $"'{file.FileName}' is empty.");
        }

        if (file.Length > options.MaxFileSizeBytes)
        {
            return (null, $"'{file.FileName}' is larger than {options.MaxFileSizeBytes / (1024 * 1024)} MB.");
        }

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension == ".jpeg")
        {
            extension = ".jpg";
        }

        var format = Formats.FirstOrDefault(candidate => candidate.Extension == extension);
        if (format is null || !format.ContentTypes.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase))
        {
            return (null, $"'{file.FileName}' must be a {AllowedTypesText} image.");
        }

        var header = new byte[12];
        await using var stream = file.OpenReadStream();
        var read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false);
        if (!format.MatchesSignature(header[..read]))
        {
            return (null, $"'{file.FileName}' is not a valid {AllowedTypesText} image.");
        }

        return (format.Extension, null);
    }
}
