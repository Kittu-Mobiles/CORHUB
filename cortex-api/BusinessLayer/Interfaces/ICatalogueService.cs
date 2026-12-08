using EstateHub.Utility.Dtos;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// The service catalogue: the three groups (Home, Education, Services), the
/// categories inside them, and the individual services inside those.
///
/// Reference data. It is read constantly and changes almost never.
/// </summary>
public interface ICatalogueService
{
    Task<IReadOnlyList<CityDto>> CitiesAsync(CancellationToken ct);

    Task<IReadOnlyList<GroupDto>> GroupsAsync(CancellationToken ct);

    /// <summary>Every category, or just one group's. Services come with them.</summary>
    Task<IReadOnlyList<CategoryDto>> CategoriesAsync(string? groupId, CancellationToken ct);

    Task<CategoryDto?> CategoryAsync(string id, CancellationToken ct);

    /// <summary>
    /// True when that service really does sit under that category. Every
    /// listing write checks it, so a listing can never point at a service from
    /// somewhere else in the catalogue.
    /// </summary>
    Task<bool> ServiceBelongsToCategoryAsync(long serviceId, string categoryId, CancellationToken ct);
}
