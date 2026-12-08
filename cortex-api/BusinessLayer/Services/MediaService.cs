using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// Where the file itself is written. Injected so the web project decides the
/// folder and the business layer stays out of hosting concerns.
/// </summary>
public sealed class MediaStorageOptions
{
    /// <summary>Absolute path to the web root — files go under it.</summary>
    public string WebRootPath { get; set; } = "";

    /// <summary>Folder inside the web root, and the first segment of the URL.</summary>
    public string Folder { get; set; } = "uploads";

    /// <summary>Refused above this. Photographs off a phone are ~2–5 MB.</summary>
    public long MaxBytes { get; set; } = 8 * 1024 * 1024;
}

/// <inheritdoc cref="IMediaService"/>
public class MediaService(EstateHubContext db, MediaStorageOptions options) : IMediaService
{
    /// <summary>
    /// What may be uploaded, and the extension each is stored with. Deciding
    /// the extension here rather than trusting the file name is deliberate: an
    /// upload named "photo.jpg.exe" is stored as a .jpg and can never be run.
    /// </summary>
    private static readonly Dictionary<string, string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp",
        ["image/gif"] = ".gif",
        ["application/pdf"] = ".pdf",
    };

    private static readonly string[] Kinds = ["listing", "property", "room", "business", "document", "avatar", "receipt", "city"];

    public async Task<Result<MediaDto>> SaveAsync(
        UploadedFile file,
        string kind,
        Guid? businessId,
        Guid? uploadedBy,
        CancellationToken ct)
    {
        kind = (kind ?? "").Trim().ToLowerInvariant();
        if (!Kinds.Contains(kind))
        {
            return Result<MediaDto>.Invalid($"Unknown upload kind. Use one of: {string.Join(", ", Kinds)}.");
        }
        if (file.Length <= 0)
        {
            return Result<MediaDto>.Invalid("That file is empty.");
        }
        if (file.Length > options.MaxBytes)
        {
            var mb = Math.Round(options.MaxBytes / 1024d / 1024d, 1);
            return Result<MediaDto>.Invalid($"That file is larger than {mb} MB. Use a smaller one.");
        }
        if (!Allowed.TryGetValue(file.ContentType ?? "", out var extension))
        {
            return Result<MediaDto>.Invalid("Only JPG, PNG, WebP, GIF or PDF files can be uploaded.");
        }

        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        // Foldered by kind and month so one directory never fills up with
        // thousands of files, and so a month's uploads can be found by eye.
        var relative = Path.Combine(options.Folder, kind, now.ToString("yyyy"), now.ToString("MM"));
        var directory = Path.Combine(options.WebRootPath, relative);

        var storedName = id.ToString("N") + extension;
        var fullPath = Path.Combine(directory, storedName);

        // Read once into memory — it is capped at a few megabytes above — so
        // the same bytes can go to both places.
        using var buffer = new MemoryStream();
        await file.Content.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        if (bytes.Length == 0)
        {
            return Result<MediaDto>.Invalid("That file is empty.");
        }

        // The browser says what the file is; the bytes must agree (27 Nov 2026).
        // A script renamed to photo.jpg is refused here, not stored and served.
        if (!LooksLike(file.ContentType!, bytes))
        {
            return Result<MediaDto>.Invalid("That file is not a real JPG, PNG, WebP, GIF or PDF. Save it again as one and upload it.");
        }

        // The disk copy is the quick one to serve. If the folder cannot be
        // written to, the upload still succeeds: the database copy below is
        // enough to show the picture.
        try
        {
            Directory.CreateDirectory(directory);
            await File.WriteAllBytesAsync(fullPath, bytes, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            /* served from the database instead */
        }

        var row = new MediaFile
        {
            Id = id,
            Kind = kind,
            BusinessId = businessId,
            UploadedBy = uploadedBy,
            OriginalName = Trim(file.FileName, 260),
            ContentType = file.ContentType!,
            ByteSize = file.Length,
            StoragePath = Path.Combine(relative, storedName).Replace('\\', '/'),
            Url = "/" + Path.Combine(relative, storedName).Replace('\\', '/'),
            CreatedAt = now
        };

        db.MediaFiles.Add(row);
        // The second home for the same bytes: what keeps the picture showing
        // when this machine's uploads folder is replaced, or is another
        // machine's altogether.
        db.MediaBlobs.Add(new MediaBlob { MediaId = id, Content = bytes, CreatedAt = now });
        await db.SaveChangesAsync(ct);

        return Result<MediaDto>.Success(ToDto(row));
    }

    public async Task<IReadOnlyList<MediaDto>> ForBusinessAsync(
        Guid businessId, string? kind, CancellationToken ct)
    {
        var query = db.MediaFiles.Where(m => m.BusinessId == businessId);

        if (!string.IsNullOrWhiteSpace(kind))
        {
            query = query.Where(m => m.Kind == kind);
        }

        var rows = await query.OrderByDescending(m => m.CreatedAt).AsNoTracking().ToListAsync(ct);
        return rows.Select(ToDto).ToList();
    }

    public async Task<MediaDto?> GetAsync(Guid id, CancellationToken ct)
    {
        var row = await db.MediaFiles.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);
        return row is null ? null : ToDto(row);
    }

    public async Task<Result<bool>> RemoveAsync(
        Guid id, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var row = await db.MediaFiles.FindAsync([id], ct);
        if (row is null)
        {
            return Result<bool>.NotFound("That file no longer exists.");
        }
        // A caller with no business never matches files that have none (avatars, receipts, documents).
        if (!isSuperAdmin && (businessId is null || row.BusinessId != businessId))
        {
            return Result<bool>.Forbidden("That file belongs to another business.");
        }

        // The row goes whether or not the file does: a database row pointing at
        // a file that is not there is worse than an orphaned file on disk.
        db.MediaFiles.Remove(row);
        await db.SaveChangesAsync(ct);

        try
        {
            var full = Path.Combine(options.WebRootPath, row.StoragePath.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(full))
            {
                File.Delete(full);
            }
        }
        catch (IOException)
        {
            /* the row is gone; a file left behind is tidied by housekeeping */
        }

        return Result<bool>.Success(true);
    }

    public async Task<RecoveredUpload?> RecoverAsync(string urlPath, CancellationToken ct)
    {
        // Every upload is stored under its own id — "…/{32 hex digits}.jpg" —
        // so the name says which row to look at, and anything not shaped like
        // that is not ours and costs no query at all.
        var name = Path.GetFileNameWithoutExtension(urlPath ?? "");
        if (!Guid.TryParseExact(name, "N", out var id))
        {
            return null;
        }

        // Already on disk — the usual case. The ordinary file handling serves
        // it, and nothing is asked of the database for a picture that is there.
        var asked = MediaPaths.Resolve(options, urlPath!.TrimStart('/'));
        if (asked is null || File.Exists(asked))
        {
            return null;
        }

        var row = await db.MediaFiles.AsNoTracking()
            .Where(m => m.Id == id)
            .Select(m => new { m.Url, m.StoragePath, m.ContentType })
            .FirstOrDefaultAsync(ct);

        // The address asked for has to be this file's own address.
        if (row is null || !string.Equals(row.Url, urlPath, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (FullPathOf(row.StoragePath) is not { } full || File.Exists(full))
        {
            return null;
        }

        var content = await db.MediaBlobs.AsNoTracking()
            .Where(b => b.MediaId == id)
            .Select(b => b.Content)
            .FirstOrDefaultAsync(ct);

        if (content is null || content.Length == 0)
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            await File.WriteAllBytesAsync(full, content, ct);
            return new RecoveredUpload(row.ContentType, content, OnDisk: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new RecoveredUpload(row.ContentType, content, OnDisk: false);
        }
    }

    /// <summary>
    /// Where a stored file lives on this machine — or null if the path would
    /// land anywhere outside the uploads folder.
    /// </summary>
    private string? FullPathOf(string storagePath) =>
        MediaPaths.Resolve(options, storagePath);

    private static string Trim(string value, int max) =>
        string.IsNullOrEmpty(value) ? "file" : value.Length <= max ? value : value[..max];

    private static MediaDto ToDto(MediaFile m) =>
        new(m.Id, m.Kind, m.OriginalName, m.ContentType, m.ByteSize, m.Url, m.CreatedAt);

    /// <summary>True when the first bytes match the declared kind of file.</summary>
    private static bool LooksLike(string contentType, byte[] b)
    {
        bool At(int offset, params byte[] sig) =>
            b.Length >= offset + sig.Length && sig.Select((x, i) => b[offset + i] == x).All(ok => ok);

        return contentType.ToLowerInvariant() switch
        {
            "image/jpeg" => At(0, 0xFF, 0xD8, 0xFF),
            "image/png" => At(0, 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A),
            "image/gif" => At(0, 0x47, 0x49, 0x46, 0x38),
            "image/webp" => At(0, 0x52, 0x49, 0x46, 0x46) && At(8, 0x57, 0x45, 0x42, 0x50),
            "application/pdf" => At(0, 0x25, 0x50, 0x44, 0x46),
            _ => false
        };
    }
}

/// <summary>
/// Clears away uploads nothing points at any more — the photographs of a room
/// or listing that was deleted, or that the owner took off during an edit.
/// Without this every replaced photo stayed on disk and in media_file for ever.
///
/// A file is only removed when no room, listing, property or business still
/// uses it, so a photo shared between two listings survives either one going.
/// </summary>
public static class MediaCleanup
{
    /// <summary>
    /// Turns a photo URL sent back by the browser into what is stored.
    ///
    /// The screens show uploads with the API's address in front
    /// ("http://host/uploads/room/…/{id}.jpg"), so an edit sends them back that
    /// way. Stored like that, the photo lost its link to its media_file row and
    /// broke the day the API moved. An upload of ours is kept root-relative
    /// ("/uploads/…") with its media id; anything else is stored as given.
    /// </summary>
    public static (string Url, Guid? MediaId) Normalise(string url)
    {
        var trimmed = (url ?? "").Trim();
        var path = trimmed;

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var abs)
            && (abs.Scheme == Uri.UriSchemeHttp || abs.Scheme == Uri.UriSchemeHttps))
        {
            path = abs.AbsolutePath;
        }

        if (!path.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
        {
            return (trimmed, null);
        }

        var name = Path.GetFileNameWithoutExtension(path);
        return Guid.TryParseExact(name, "N", out var id)
            ? (path, id)
            : (trimmed, null);
    }

    /// <summary>
    /// Deletes uploads nothing uses any more. Only files the given business uploaded
    /// itself are ever touched (27 Nov 2026): a photo address copied from another
    /// account onto a room or listing must never let its removal delete their file.
    /// </summary>
    public static async Task PurgeUnusedAsync(
        EstateHubContext db,
        MediaStorageOptions? options,
        IEnumerable<Guid?> candidates,
        Guid ownerBusinessId,
        CancellationToken ct)
    {
        var ids = candidates.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        try
        {
            var rows = await db.MediaFiles
                .Where(m => ids.Contains(m.Id) && m.BusinessId == ownerBusinessId)
                .ToListAsync(ct);
            var removed = new List<MediaFile>();

            foreach (var row in rows)
            {
                // The stored name is a fresh GUID, so matching on it also finds
                // a photo saved with the API's full address in front of it.
                var tail = "/" + Path.GetFileName(row.StoragePath);
                if (tail.Length < 30)
                {
                    continue;
                }

                var id = row.Id;
                var inUse =
                    await db.RoomImages.AnyAsync(i => i.MediaId == id || i.Url.EndsWith(tail), ct) ||
                    await db.ServiceListingImages.AnyAsync(i => i.MediaId == id || i.Url.EndsWith(tail), ct) ||
                    await db.PropertyImages.AnyAsync(i => i.MediaId == id || i.Url.EndsWith(tail), ct) ||
                    await db.BusinessPhotos.AnyAsync(i => i.Url.EndsWith(tail), ct) ||
                    await db.BusinessDocuments.AnyAsync(i => i.Url.EndsWith(tail), ct) ||
                    await db.PropertyDocuments.AnyAsync(i => i.Url.EndsWith(tail), ct);

                if (!inUse)
                {
                    db.MediaFiles.Remove(row);
                    removed.Add(row);
                }
            }

            if (removed.Count == 0)
            {
                return;
            }

            await db.SaveChangesAsync(ct);

            if (options is null || string.IsNullOrEmpty(options.WebRootPath))
            {
                return;
            }

            foreach (var row in removed)
            {
                try
                {
                    var full = Path.Combine(
                        options.WebRootPath,
                        row.StoragePath.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(full))
                    {
                        File.Delete(full);
                    }
                }
                catch (IOException)
                {
                    /* the row is gone; a file left behind is harmless */
                }
                catch (UnauthorizedAccessException)
                {
                    /* same */
                }
            }
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Tidying up must never fail the save the owner actually asked for.
        }
    }
}

/// <summary>Turns a stored path into one on this machine, safely.</summary>
internal static class MediaPaths
{
    public static string? Resolve(MediaStorageOptions options, string storagePath)
    {
        var root = Path.GetFullPath(Path.Combine(options.WebRootPath, options.Folder));
        var full = Path.GetFullPath(Path.Combine(
            options.WebRootPath, (storagePath ?? "").Replace('/', Path.DirectorySeparatorChar)));

        return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? full
            : null;
    }
}

/// <summary>
/// Copies into the database every upload that is on this machine's disk but
/// not yet in the database — the photographs taken before the database kept a
/// copy. Runs once, shortly after start-up, on whichever machine it starts on:
/// each machine contributes the files it happens to hold, so pictures that
/// were uploaded through one copy of the API become visible through all of
/// them. A file no machine has any more cannot be brought back by this.
/// </summary>
public sealed class MediaBackfill(
    IServiceScopeFactory scopes,
    MediaStorageOptions options,
    ILogger<MediaBackfill> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Let the API finish starting (and the database patches run) first.
            await Task.Delay(TimeSpan.FromSeconds(45), stoppingToken);
            await RunAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            /* shutting down */
        }
        catch (Exception ex)
        {
            // Housekeeping: a failure here must never take the API down.
            log.LogWarning(ex, "Copying uploads into the database did not finish.");
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EstateHubContext>();

        var todo = await db.MediaFiles.AsNoTracking()
            .Where(m => !db.MediaBlobs.Any(b => b.MediaId == m.Id))
            .Select(m => new { m.Id, m.StoragePath })
            .ToListAsync(ct);

        int copied = 0, missing = 0;

        foreach (var file in todo)
        {
            ct.ThrowIfCancellationRequested();

            var full = MediaPaths.Resolve(options, file.StoragePath);
            if (full is null || !File.Exists(full) || new FileInfo(full).Length > options.MaxBytes)
            {
                missing++;
                continue;
            }

            try
            {
                var bytes = await File.ReadAllBytesAsync(full, ct);
                if (bytes.Length == 0)
                {
                    missing++;
                    continue;
                }

                db.MediaBlobs.Add(new MediaBlob { MediaId = file.Id, Content = bytes });
                await db.SaveChangesAsync(ct);
                copied++;
            }
            catch (Exception ex) when (ex is DbUpdateException or IOException or UnauthorizedAccessException)
            {
                // Another copy of the API got there first, or the row or the
                // file went while this was running. Either way, move on.
                missing++;
            }
            finally
            {
                // One picture at a time: nothing is held once it is saved.
                db.ChangeTracker.Clear();
            }
        }

        if (todo.Count > 0)
        {
            log.LogInformation(
                "Uploads copied into the database: {Copied}. Not on this machine's disk: {Missing}.",
                copied, missing);
        }
    }
}
