using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.Utility.Dtos;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <inheritdoc cref="ICatalogueService"/>
public class CatalogueService(EstateHubContext db) : ICatalogueService
{
    public async Task<IReadOnlyList<CityDto>> CitiesAsync(CancellationToken ct) =>
        await db.Cities
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder)
            .Select(c => new CityDto(c.Id, c.Name, c.State, c.Landmark))
            .AsNoTracking()
            .ToListAsync(ct);

    public async Task<IReadOnlyList<GroupDto>> GroupsAsync(CancellationToken ct) =>
        await db.ServiceGroups
            .OrderBy(g => g.SortOrder)
            .Select(g => new GroupDto(g.Id, g.Name, g.Blurb, g.Icon, g.Accent, g.Tint, g.LineColour))
            .AsNoTracking()
            .ToListAsync(ct);

    public async Task<IReadOnlyList<CategoryDto>> CategoriesAsync(string? groupId, CancellationToken ct)
    {
        var query = db.ServiceCategories
            .Include(c => c.Section)
            .Include(c => c.Services)
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(groupId))
        {
            query = query.Where(c => c.GroupId == groupId);
        }

        var rows = await query.OrderBy(c => c.SortOrder).ToListAsync(ct);
        return rows.Select(c => c.ToDto()).ToList();
    }

    public async Task<CategoryDto?> CategoryAsync(string id, CancellationToken ct)
    {
        var row = await db.ServiceCategories
            .Include(c => c.Section)
            .Include(c => c.Services)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, ct);

        return row?.ToDto();
    }

    public Task<bool> ServiceBelongsToCategoryAsync(long serviceId, string categoryId, CancellationToken ct) =>
        db.CatalogueServices.AnyAsync(s => s.Id == serviceId && s.CategoryId == categoryId, ct);
}
