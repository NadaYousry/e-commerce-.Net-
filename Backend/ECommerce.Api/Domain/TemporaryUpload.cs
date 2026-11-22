using ECommerce.Api.Entities;

namespace ECommerce.Api.Domain;

/// <summary>
/// An image an admin uploaded on the "New product" page before the product exists. When the product is
/// created, the file is copied to permanent product storage and this row is deleted. Uploads that are never
/// used expire and are cleaned up by a background job.
/// </summary>
public sealed class TemporaryUpload
{
    /// <summary>Random id handed to the browser. It can't be guessed, and it only works for the admin who uploaded it.</summary>
    public Guid Id { get; set; }

    public Guid UploadedByUserId { get; set; }
    public ApplicationUser UploadedBy { get; set; } = null!;

    /// <summary>Where the file is, e.g. "temp/3f2a....jpg" (a generated name, never the uploaded one).</summary>
    public required string StorageKey { get; set; }

    public required string ContentType { get; set; }
    public long SizeBytes { get; set; }

    /// <summary>The name the admin's file had, cleaned up. Only ever displayed, never used as a path.</summary>
    public required string OriginalFileName { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
}
