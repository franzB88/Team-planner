namespace TeamPlanner.Api.Common;

/// <summary>
/// Blob containers PPM writes to. Each holds one kind of file so lifecycle rules (retention,
/// soft delete) can be set per container in Bicep.
/// </summary>
public enum FileContainer
{
    /// <summary>Uploaded drawing PDFs, exactly as uploaded.</summary>
    Originals,
    /// <summary>Rendered tile pyramids of drawing pages (written by the processing job).</summary>
    Tiles,
    /// <summary>Photos and attachments of items.</summary>
    Media,
}

/// <summary>
/// Metadata of one immutable file in blob storage. Files are written once under a new name and
/// never overwritten, so an app rollback never needs a file rollback (docs/deployment.md).
/// Access control is the job of the module that owns the file (Drawings, Media), not of Files.
/// </summary>
public sealed class StoredFile
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TenantId { get; init; }
    public FileContainer Container { get; init; }

    /// <summary>Blob name inside the container, e.g. <c>{tenant}/2026/11/{id}</c>.</summary>
    public required string BlobName { get; init; }

    public required string ContentType { get; init; }

    /// <summary>File name as uploaded by the user, for downloads. Not used for storage.</summary>
    public string? OriginalFileName { get; init; }

    public long SizeBytes { get; init; }

    /// <summary>SHA-256 of the content, to detect duplicates and verify restores.</summary>
    public required byte[] Sha256 { get; init; }

    public Guid? UploadedByUserId { get; init; }
    public DateTimeOffset UploadedAt { get; init; }
}
