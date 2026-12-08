using EstateHub.BusinessLayer.Interfaces;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Reference data: the cities, the three service groups, and the categories
/// and services inside them.
///
/// Everything here is public and effectively immutable, so it is cached hard —
/// the catalogue is 60 categories and 289 services and there is no reason to
/// fetch it on every page.
/// </summary>
[AllowAnonymous]
[ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any)]
public class CatalogueController(ICatalogueService catalogue) : ApiControllerBase
{
    [HttpGet("cities")]
    public async Task<ActionResult<IEnumerable<CityDto>>> Cities(CancellationToken ct) =>
        Ok(await catalogue.CitiesAsync(ct));

    [HttpGet("groups")]
    public async Task<ActionResult<IEnumerable<GroupDto>>> Groups(CancellationToken ct) =>
        Ok(await catalogue.GroupsAsync(ct));

    /// <summary>
    /// Every category, or just one group's — `?group=home` for Home services.
    /// The individual services come with them.
    /// </summary>
    [HttpGet("categories")]
    public async Task<ActionResult<IEnumerable<CategoryDto>>> Categories(
        [FromQuery] string? group, CancellationToken ct) =>
        Ok(await catalogue.CategoriesAsync(group, ct));

    [HttpGet("categories/{id}")]
    public async Task<ActionResult<CategoryDto>> Category(string id, CancellationToken ct)
    {
        var row = await catalogue.CategoryAsync(id, ct);
        return row is null ? NotFound() : Ok(row);
    }
}
