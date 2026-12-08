using EstateHub.Utility.Dtos;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// Files people upload — listing photographs above all.
///
/// The bytes go to disk and only the path reaches the database, so an image is
/// fetched from a URL like any other static file instead of being carried
/// through the API as base64.
/// </summary>
public interface IMediaService
{
    /// <summary>
    /// Stores one uploaded file and returns where it now lives. `kind` decides
    /// the folder: "listing", "property", "business" or "document".
    /// </summary>
    Task<Result<MediaDto>> SaveAsync(
        UploadedFile file,
        string kind,
        Guid? businessId,
        Guid? uploadedBy,
        CancellationToken ct);

    /// <summary>Everything one business has uploaded, newest first.</summary>
    Task<IReadOnlyList<MediaDto>> ForBusinessAsync(Guid businessId, string? kind, CancellationToken ct);

    Task<MediaDto?> GetAsync(Guid id, CancellationToken ct);

    /// <summary>Removes the row and the file on disk.</summary>
    Task<Result<bool>> RemoveAsync(Guid id, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /// <summary>
    /// For an upload somebody has asked for by address — "/uploads/…" — that
    /// is not on this machine's disk: fetches it from the database and puts it
    /// back. Null when the disk already has it, or the database does not.
    /// </summary>
    Task<RecoveredUpload?> RecoverAsync(string urlPath, CancellationToken ct);
}

/// <summary>
/// One uploaded file, described without depending on ASP.NET types — the
/// business layer has no reason to know what an IFormFile is.
/// </summary>
public sealed record UploadedFile(
    string FileName,
    string ContentType,
    long Length,
    Stream Content);

/// <summary>
/// An upload brought back from the database.
/// </summary>
/// <param name="OnDisk">
/// True when it was written back to the uploads folder, where the ordinary
/// file handling will now find it. False when the folder could not be written
/// to, and the bytes here are the only way to answer.
/// </param>
public sealed record RecoveredUpload(string ContentType, byte[] Content, bool OnDisk);
