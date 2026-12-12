using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TeamPlanner.Api.Data;

namespace TeamPlanner.Api.Common;

/// <summary>
/// Public service of the Files module. Other modules (Drawings, Media) store uploads through it
/// and ask it for browser read URLs; they decide who may see a file, this service does not.
/// </summary>
public sealed class FileService(PlannerDbContext db, IBlobStore store, TimeProvider clock, IOptions<FileStorageOptions> options)
{
    /// <summary>
    /// Writes <paramref name="content"/> under a new, never reused blob name and records its
    /// metadata (size, SHA-256). The blob is written first and the row saved afterwards, so a
    /// crash in between leaves at most an unreferenced blob, never a row without a file.
    /// </summary>
    public async Task<StoredFile> StoreAsync(Guid tenantId, FileContainer container, Stream content, string contentType,
        string? originalFileName, Guid? uploadedBy, CancellationToken ct)
    {
        var id = Guid.CreateVersion7();
        var now = clock.GetUtcNow();
        var blobName = $"{tenantId:N}/{now:yyyy}/{now:MM}/{id:N}";

        await using var hashing = new HashingStream(content);
        await store.WriteOnceAsync(container, blobName, hashing, contentType, ct);

        var file = new StoredFile
        {
            Id = id,
            TenantId = tenantId,
            Container = container,
            BlobName = blobName,
            ContentType = contentType,
            OriginalFileName = SafeFileName(originalFileName),
            SizeBytes = hashing.BytesRead,
            Sha256 = hashing.GetHash(),
            UploadedByUserId = uploadedBy,
            UploadedAt = now,
        };
        db.StoredFiles.Add(file);
        await db.SaveChangesAsync(ct);
        return file;
    }

    // Browsers on Windows may send a full path; keep only the last segment, whatever the separator.
    private static string? SafeFileName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var last = name[(name.LastIndexOfAny(['/', '\\']) + 1)..].Trim();
        return last.Length == 0 ? null : last.Length <= 260 ? last : last[^260..];
    }

    /// <summary>Short-lived URL for the browser. The caller has already checked access.</summary>
    public async Task<Uri?> CreateReadUrlAsync(Guid fileId, CancellationToken ct)
    {
        var file = await db.StoredFiles.SingleOrDefaultAsync(f => f.Id == fileId, ct);
        return file is null ? null : await store.CreateReadUrlAsync(file.Container, file.BlobName, options.Value.ReadUrlLifetime, ct);
    }

    /// <summary>Opens a stored file for server-side processing.</summary>
    public async Task<Stream?> OpenReadAsync(Guid fileId, CancellationToken ct)
    {
        var file = await db.StoredFiles.SingleOrDefaultAsync(f => f.Id == fileId, ct);
        return file is null ? null : await store.OpenReadAsync(file.Container, file.BlobName, ct);
    }

    /// <summary>Read-only stream wrapper that computes SHA-256 and the length while the blob is uploaded.</summary>
    private sealed class HashingStream(Stream inner) : Stream
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        public long BytesRead { get; private set; }
        public byte[] GetHash() => _hash.GetHashAndReset();

        public override int Read(byte[] buffer, int offset, int count) => Track(buffer.AsSpan(offset, inner.Read(buffer, offset, count)));
        public override int Read(Span<byte> buffer) => Track(buffer[..inner.Read(buffer)]);

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            var n = await inner.ReadAsync(buffer, ct);
            return Track(buffer.Span[..n]);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
            ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();

        private int Track(ReadOnlySpan<byte> data)
        {
            _hash.AppendData(data);
            BytesRead += data.Length;
            return data.Length;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => BytesRead; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) _hash.Dispose();
            base.Dispose(disposing);
        }
    }
}

/// <summary>Serves signed URLs of the local development store. Not mapped when Azure Blob is used.</summary>
public static class LocalFileEndpoints
{
    public static void MapLocalFileEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/files/local/{container}/{**name}", (string container, string name, long exp, string sig, IBlobStore store) =>
        {
            if (store is not LocalBlobStore local) return Results.NotFound();
            var resolved = local.Resolve(container, name, exp, sig);
            return resolved is null
                ? Results.NotFound()
                // Range requests: the viewer reads single tiles out of a pack (docs/pdf-viewer.md).
                : Results.File(resolved.Value.Path, resolved.Value.ContentType, enableRangeProcessing: true);
        }).AllowAnonymous().ExcludeFromDescription();
    }
}
