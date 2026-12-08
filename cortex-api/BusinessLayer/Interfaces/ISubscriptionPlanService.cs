using EstateHub.Utility.Dtos;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// The price list: what the platform sells to owners and to users.
///
/// This defines what is on offer. It deliberately says nothing about who has
/// bought what — recording a subscription is a separate job, and mixing the
/// two would mean every price correction had to reckon with live billing.
/// </summary>
public interface ISubscriptionPlanService
{
    /// <summary>
    /// Every plan, both audiences, active or not. What the admin screen reads.
    /// </summary>
    Task<IReadOnlyList<SubscriptionPlanDto>> AllAsync(string? audience, CancellationToken ct);

    /// <summary>
    /// What a pricing page shows: one audience, active only, in order.
    /// </summary>
    /// <param name="type">
    /// For owner plans: "home", "education" or "services" narrows the list to
    /// that type's plans and the ones sold to every owner. Empty returns all.
    /// </param>
    Task<IReadOnlyList<SubscriptionPlanDto>> PublicAsync(
        string audience, string? type, CancellationToken ct);

    /// <summary>The live price list, priced for one country's buyers when a country id is given.</summary>
    Task<IReadOnlyList<SubscriptionPlanDto>> PublicAsync(
        string audience, string? type, string? countryId, CancellationToken ct);

    /// <summary>Switched-on countries that have prices: India in rupees, the rest once they have a rate.</summary>
    Task<IReadOnlyList<SellingCountryDto>> SellingCountriesAsync(CancellationToken ct);

    Task<SubscriptionPlanDto?> GetAsync(Guid id, CancellationToken ct);

    /// <summary>Creates a plan, or replaces one. Features are replaced wholesale.</summary>
    Task<Result<SubscriptionPlanDto>> SaveAsync(SavePlanRequest req, CancellationToken ct);

    /// <summary>Takes a plan off sale, or puts it back, without losing it.</summary>
    Task<Result<SubscriptionPlanDto>> SetActiveAsync(Guid id, bool active, CancellationToken ct);

    /// <summary>Moves a plan along its audience's pricing table.</summary>
    Task<Result<SubscriptionPlanDto>> ReorderAsync(Guid id, int sortOrder, CancellationToken ct);

    /// <summary>
    /// Deletes for good. Deactivating is almost always what is wanted — this is
    /// for clearing a plan created by mistake.
    /// </summary>
    Task<Result<bool>> DeleteAsync(Guid id, CancellationToken ct);
}
