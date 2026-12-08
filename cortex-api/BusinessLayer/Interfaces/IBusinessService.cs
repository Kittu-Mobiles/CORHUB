using EstateHub.Utility.Dtos;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// An owner's business profile: who they are, where they work, when they are
/// open, and which parts of the catalogue they cover.
///
/// This is what a customer reads before deciding to call, and what decides
/// whether the business appears in a directory at all — a business only shows
/// up in categories it has said it works in, and in cities it has listed.
/// </summary>
public interface IBusinessService
{
    /// <summary>The profile for one business, or null when there is none yet.</summary>
    Task<BusinessDto?> GetAsync(Guid businessId, CancellationToken ct);

    /// <summary>The profile belonging to one account, by the account's id.</summary>
    Task<BusinessDto?> ForOwnerAsync(Guid ownerId, CancellationToken ct);

    /// <summary>
    /// Creates the profile on first save and updates it after that, so an
    /// owner never has to think about which of the two they are doing.
    /// Categories, photos and documents are saved separately.
    /// </summary>
    Task<Result<BusinessDto>> SaveAsync(
        SaveBusinessRequest req, Guid ownerId, Guid? businessId, CancellationToken ct);

    /// <summary>
    /// Replaces the categories the business works in, and the services ticked
    /// inside each. This is what puts them in the directory.
    /// </summary>
    Task<Result<BusinessDto>> SaveCategoriesAsync(
        SaveCategoriesRequest req, Guid businessId, CancellationToken ct);

    /// <summary>Adds work photos. They are uploaded through the media API first.</summary>
    Task<Result<BusinessDto>> AddPhotosAsync(
        List<string> urls, Guid businessId, CancellationToken ct);

    Task<Result<BusinessDto>> RemovePhotoAsync(long photoId, Guid businessId, CancellationToken ct);

    /// <summary>Adds verification papers — the licence, the GST certificate.</summary>
    Task<Result<BusinessDto>> AddDocumentsAsync(
        List<SaveDocumentInput> documents, Guid businessId, CancellationToken ct);

    Task<Result<BusinessDto>> RemoveDocumentAsync(
        long documentId, Guid businessId, CancellationToken ct);
}
