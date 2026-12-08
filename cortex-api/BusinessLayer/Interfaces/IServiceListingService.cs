using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// What a business advertises: one listing per service it offers, with its own
/// photographs, price and areas covered.
///
/// This is the whole of the Home / Education / Services side of the platform —
/// an owner creates listings here and a user browses them.
/// </summary>
public interface IServiceListingService
{
    /// <summary>
    /// What users browse: approved by an administrator and still offered.
    /// Filters are optional and combine.
    /// </summary>
    Task<IReadOnlyList<ServiceListingDto>> BrowseAsync(
        string? groupId,
        string? categoryId,
        string? cityId,
        long? serviceId,
        CancellationToken ct,
        string? q = null);

    /// <summary>
    /// One listing. Anyone may read an approved, live one; an unapproved or
    /// withdrawn one is visible only to the business that owns it, and to an
    /// administrator.
    /// </summary>
    Task<ServiceListingDto?> GetAsync(Guid id, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /// <summary>Everything one business has listed, at any status or state.</summary>
    Task<IReadOnlyList<ServiceListingDto>> MineAsync(Guid businessId, CancellationToken ct);

    /// <summary>How many live listings sit under each category of one group.</summary>
    Task<IReadOnlyList<CategoryCountDto>> CountsByCategoryAsync(
        string groupId, string? cityId, CancellationToken ct);

    Task<Result<ServiceListingDto>> CreateAsync(
        CreateServiceListingRequest req, Guid businessId, CancellationToken ct);

    Task<Result<ServiceListingDto>> UpdateAsync(
        UpdateServiceListingRequest req, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /// <summary>Withdraws a listing, or puts it back on offer. Nothing is deleted.</summary>
    Task<Result<ServiceListingDto>> SetStateAsync(
        Guid id, ListingState state, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /// <summary>
    /// Deletes for good, with its photographs. Withdrawing is what an owner
    /// normally wants; this is for clearing a mistake.
    /// </summary>
    Task<Result<bool>> DeleteAsync(Guid id, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /* ------------------------------ moderation ----------------------------- */

    /// <summary>
    /// Every service listing on the platform, whatever its status, for the
    /// Super Admin's approval queue. Filters are optional and combine.
    /// </summary>
    Task<IReadOnlyList<ServiceListingDto>> ForReviewAsync(
        string? status, string? groupId, string? term, CancellationToken ct);

    /// <summary>
    /// Approves or rejects one. Nothing reaches a customer until it is
    /// approved, and a rejection must carry a reason the owner can read.
    /// </summary>
    Task<Result<ServiceListingDto>> ModerateAsync(
        Guid id, ModerationStatus status, string? reason, Guid actorId, CancellationToken ct);

    /// <summary>
    /// How one business's listings split across pending, approved and
    /// rejected — the strip at the top of My services.
    /// </summary>
    Task<ModerationCountsDto> ModerationCountsAsync(Guid businessId, CancellationToken ct);
}
