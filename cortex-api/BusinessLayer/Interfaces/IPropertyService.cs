using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// Sites, houses and co-working space.
///
/// A property carries two independent answers: whether an administrator has
/// approved it, and where it is in its own life — on the market, sold, rented
/// out or withdrawn. Nothing is ever deleted by an owner closing a deal.
/// </summary>
public interface IPropertyService
{
    /// <summary>
    /// What buyers and tenants browse: approved and still on the market.
    /// Every filter is optional and they combine.
    /// </summary>
    Task<IReadOnlyList<PropertyDto>> BrowseAsync(
        string? category,
        string? listing,
        string? cityId,
        string? term,
        CancellationToken ct);

    /// <summary>
    /// One property. Anyone may read an approved, live one; anything else is
    /// visible only to the business that owns it, and to an administrator.
    /// </summary>
    Task<PropertyDto?> GetAsync(Guid id, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /// <summary>The caller's whole book, or just one state of it.</summary>
    Task<IReadOnlyList<PropertyDto>> MineAsync(Guid businessId, ListingState? state, CancellationToken ct);

    /// <summary>How many of one business's properties sit in each state.</summary>
    Task<StateCountsDto> CountsAsync(Guid businessId, CancellationToken ct);

    /// <summary>How many live properties there are in each category.</summary>
    Task<IReadOnlyList<CategoryCountDto>> PublicCountsAsync(string? cityId, CancellationToken ct);

    Task<Result<PropertyDto>> CreateAsync(
        CreatePropertyRequest req, Guid businessId, CancellationToken ct);

    Task<Result<PropertyDto>> UpdateAsync(
        UpdatePropertyRequest req, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /// <summary>
    /// Marks a property sold, rented out, withdrawn, or back on the market.
    /// Only a sale can be sold and only a rental can be rented.
    /// </summary>
    Task<Result<PropertyDto>> SetStateAsync(
        Guid id,
        ListingState state,
        decimal? closedAmount,
        Guid? businessId,
        bool isSuperAdmin,
        CancellationToken ct);

    /// <summary>
    /// Deletes for good, with its photographs and documents. Withdrawing is
    /// what an owner normally wants; this is for clearing a mistake.
    /// </summary>
    Task<Result<bool>> DeleteAsync(Guid id, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /* ------------------------------ moderation ----------------------------- */

    /// <summary>
    /// Every property on the platform, whatever its status, for the Super
    /// Admin's approval queue. Filters are optional and combine.
    /// </summary>
    Task<IReadOnlyList<PropertyDto>> ForReviewAsync(
        string? status, string? category, string? term, CancellationToken ct);

    /// <summary>
    /// Approves or rejects one. Nothing reaches a buyer until it is approved,
    /// and a rejection must carry a reason the owner can read.
    /// </summary>
    Task<Result<PropertyDto>> ModerateAsync(
        Guid id, ModerationStatus status, string? reason, Guid actorId, CancellationToken ct);

    /// <summary>
    /// How one business's properties split across pending, approved and
    /// rejected — the strip at the top of My properties.
    /// </summary>
    Task<ModerationCountsDto> ModerationCountsAsync(Guid businessId, CancellationToken ct);
}
