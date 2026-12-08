using EstateHub.DataAccess.Context;
using EstateHub.BusinessLayer.Services;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Platform-wide switches. Reading the state is open to any signed-in caller,
/// because every screen needs to know which service groups are running.
/// Changing it is Super Admin only.
/// </summary>
[Authorize]
public class PlatformController(EstateHubContext db) : ApiControllerBase
{
    private static string GroupKey(string groupId) => $"group.{groupId.ToLowerInvariant()}.enabled";

    /* ------------------------------- reading ------------------------------- */

    [HttpGet("service-groups")]
    public async Task<ActionResult<IEnumerable<ServiceGroupStateDto>>> Groups(CancellationToken ct)
    {
        var settings = await db.PlatformSettings.AsNoTracking().ToDictionaryAsync(s => s.Key, s => s.Value, ct);
        var groups = await db.ServiceGroups.AsNoTracking().OrderBy(g => g.SortOrder).ToListAsync(ct);

        var out_ = new List<ServiceGroupStateDto>();
        foreach (var g in groups)
        {
            var catIds = await db.ServiceCategories
                .Where(c => c.GroupId == g.Id)
                .Select(c => c.Id)
                .ToListAsync(ct);

            out_.Add(new ServiceGroupStateDto(
                g.Id,
                g.Name,
                IsEnabled(settings, g.Id),
                catIds.Count,
                await db.CatalogueServices.CountAsync(s => catIds.Contains(s.CategoryId), ct),
                // What stopping this group would actually take off the site:
                // approved *and* still offered, the same pair Browse filters on.
                // Counting withdrawn listings here told the admin a group was
                // busier than any user could see.
                await db.ServiceListings.CountAsync(
                    l => l.GroupId == g.Id
                         && l.Status == ModerationStatus.Approved
                         && l.State == ListingState.Live, ct),
                await db.BusinessCategories
                    .Where(bc => catIds.Contains(bc.CategoryId))
                    .Select(bc => bc.BusinessId)
                    .Distinct()
                    .CountAsync(ct),
                await db.Leads.CountAsync(l => l.CategoryId != null && catIds.Contains(l.CategoryId), ct)));
        }
        return Ok(out_);
    }

    /// <summary>Absent means running: a new group is live until switched off.</summary>
    private static bool IsEnabled(IReadOnlyDictionary<string, string> settings, string groupId) =>
        !settings.TryGetValue(GroupKey(groupId), out var v) || v != "false";

    /* ------------------------------- writing ------------------------------- */

    [HttpPost("service-groups/set")]
    [Authorize(Roles = "superadmin")]
    public async Task<IActionResult> SetGroup(SetGroupEnabledRequest req, CancellationToken ct)
    {
        var group = await db.ServiceGroups.FindAsync([req.GroupId], ct);
        if (group is null)
        {
            return NotFound(new { error = "No such service group." });
        }

        // Refuse to stop the last running group: a marketplace with nothing in
        // it is a broken page, not a configuration.
        if (!req.Enabled)
        {
            var settings = await db.PlatformSettings.AsNoTracking()
                .ToDictionaryAsync(s => s.Key, s => s.Value, ct);
            var running = await db.ServiceGroups
                .Select(g => g.Id)
                .ToListAsync(ct);

            var stillRunning = running.Count(id => IsEnabled(settings, id) && id != req.GroupId);
            if (stillRunning == 0)
            {
                return BadRequest(new { error = "At least one service group has to stay running." });
            }
        }

        var key = GroupKey(req.GroupId);
        var row = await db.PlatformSettings.FindAsync([key], ct);
        if (row is null)
        {
            db.PlatformSettings.Add(new PlatformSetting
            {
                Key = key,
                Value = req.Enabled ? "true" : "false",
                UpdatedBy = AccountId
            });
        }
        else
        {
            row.Value = req.Enabled ? "true" : "false";
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = AccountId;
        }

        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Puts every group back into service, with every category and service in it.</summary>
    [HttpPost("service-groups/start-all")]
    [Authorize(Roles = "superadmin")]
    public async Task<IActionResult> StartAll(CancellationToken ct)
    {
        var rows = await db.PlatformSettings
            .Where(s => (s.Key.StartsWith("group.") || s.Key.StartsWith("category.") || s.Key.StartsWith("service.") || s.Key.StartsWith("edutrack."))
                        && s.Key.EndsWith(".enabled"))
            .ToListAsync(ct);

        foreach (var r in rows)
        {
            r.Value = "true";
            r.UpdatedAt = DateTimeOffset.UtcNow;
            r.UpdatedBy = AccountId;
        }

        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /* ---------------- one category or one service at a time ---------------- */

    /// <summary>
    /// What is stopped inside the running groups. Every screen reads this, so
    /// a stopped category or service leaves the customer's pages and the
    /// owner's "add a listing" picker together.
    /// </summary>
    [HttpGet("catalogue-switches")]
    public async Task<ActionResult<CatalogueSwitchesDto>> CatalogueSwitches(CancellationToken ct)
    {
        var stops = await GroupSwitch.StoppedCatalogueAsync(db, ct);
        var ids = stops.Services.ToList();
        var services = await db.CatalogueServices.AsNoTracking()
            .Where(s => ids.Contains(s.Id))
            .Select(s => new StoppedServiceDto(s.CategoryId, s.Id, s.Name))
            .ToListAsync(ct);
        return Ok(new CatalogueSwitchesDto(stops.Categories.ToList(), services) { EduTracks = stops.EduTracks.ToList() });
    }

    /// <summary>One group opened up on the Service control screen: each category, each service, and what is live in it.</summary>
    [HttpGet("service-groups/{groupId}/categories")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<IEnumerable<CategoryControlDto>>> GroupCategories(string groupId, CancellationToken ct)
    {
        var stops = await GroupSwitch.StoppedCatalogueAsync(db, ct);

        var categories = await db.ServiceCategories.AsNoTracking()
            .Where(c => c.GroupId == groupId)
            .OrderBy(c => c.SortOrder)
            .Select(c => new { c.Id, c.Name, c.Icon, c.SectionId })
            .ToListAsync(ct);
        if (categories.Count == 0)
        {
            return NotFound(new { error = "No such service group." });
        }

        var catIds = categories.Select(c => c.Id).ToList();
        var sections = await db.ServiceSections.AsNoTracking()
            .Where(s => s.GroupId == groupId)
            .ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var services = await db.CatalogueServices.AsNoTracking()
            .Where(s => catIds.Contains(s.CategoryId))
            .OrderBy(s => s.SortOrder)
            .Select(s => new { s.Id, s.CategoryId, s.Name })
            .ToListAsync(ct);

        // What a stop would take off the site: approved and still offered.
        var live = await db.ServiceListings.AsNoTracking()
            .Where(l => catIds.Contains(l.CategoryId)
                        && l.Status == ModerationStatus.Approved
                        && l.State == ListingState.Live)
            .Select(l => new { l.CategoryId, l.ServiceId, l.BusinessId })
            .ToListAsync(ct);
        var businesses = await db.BusinessCategories.AsNoTracking()
            .Where(bc => catIds.Contains(bc.CategoryId))
            .Select(bc => new { bc.CategoryId, bc.BusinessId })
            .ToListAsync(ct);
        var leads = await db.Leads.AsNoTracking()
            .Where(l => l.CategoryId != null && catIds.Contains(l.CategoryId))
            .GroupBy(l => l.CategoryId!)
            .Select(g => new { CategoryId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CategoryId, x => x.Count, ct);

        var out_ = categories.Select(c => new CategoryControlDto(
            c.Id,
            c.Name,
            sections.TryGetValue(c.SectionId, out var sec) ? sec : "",
            c.Icon,
            // Its own switch only: a stopped Education category is shown on its own card.
            !stops.OwnCategories.Contains(c.Id),
            live.Count(l => l.CategoryId == c.Id),
            businesses.Where(b => b.CategoryId == c.Id).Select(b => b.BusinessId).Distinct().Count(),
            leads.TryGetValue(c.Id, out var n) ? n : 0,
            services
                .Where(s => s.CategoryId == c.Id)
                .Select(s => new ServiceControlDto(
                    s.Id,
                    s.Name,
                    !stops.Services.Contains(s.Id),
                    live.Count(l => l.ServiceId == s.Id)))
                .ToList()))
            .ToList();

        return Ok(out_);
    }

    /// <summary>Stops or starts one category, or one service inside it.</summary>
    [HttpPost("catalogue/set")]
    [Authorize(Roles = "superadmin")]
    public async Task<IActionResult> SetCatalogueItem(SetCatalogueEnabledRequest req, CancellationToken ct)
    {
        string key;
        if (req.ServiceId is long serviceId)
        {
            if (!await db.CatalogueServices.AnyAsync(s => s.Id == serviceId, ct))
            {
                return NotFound(new { error = "No such service." });
            }
            key = GroupSwitch.ServiceKey(serviceId);
        }
        else if (!string.IsNullOrWhiteSpace(req.CategoryId))
        {
            if (!await db.ServiceCategories.AnyAsync(c => c.Id == req.CategoryId, ct))
            {
                return NotFound(new { error = "No such category." });
            }
            key = GroupSwitch.CategoryKey(req.CategoryId);
        }
        else
        {
            return BadRequest(new { error = "Say which category or service to switch." });
        }

        await WriteAsync(key, req.Enabled, ct);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Starts every category and service inside one group again.</summary>
    [HttpPost("catalogue/start-group")]
    [Authorize(Roles = "superadmin")]
    public async Task<IActionResult> StartGroupItems(StartGroupItemsRequest req, CancellationToken ct)
    {
        var catIds = await db.ServiceCategories
            .Where(c => c.GroupId == req.GroupId)
            .Select(c => c.Id)
            .ToListAsync(ct);
        var keys = catIds.Select(GroupSwitch.CategoryKey).ToList();
        var serviceIds = await db.CatalogueServices
            .Where(s => catIds.Contains(s.CategoryId))
            .Select(s => s.Id)
            .ToListAsync(ct);
        keys.AddRange(serviceIds.Select(GroupSwitch.ServiceKey));
        if (req.GroupId == FiveGroups.Education)
        {
            keys.AddRange(EducationTracks.All.Select(t => GroupSwitch.EduTrackKey(t.Id)));
        }

        var rows = await db.PlatformSettings.Where(s => keys.Contains(s.Key) && s.Value == "false").ToListAsync(ct);
        foreach (var r in rows)
        {
            r.Value = "true";
            r.UpdatedAt = DateTimeOffset.UtcNow;
            r.UpdatedBy = AccountId;
        }
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Stops or starts one of the three Education categories as a whole —
    /// Schools, Colleges &amp; Tuitions / Training &amp; Coaching / Study Abroad. What
    /// was stopped inside it one by one stays as it was.
    /// </summary>
    [HttpPost("catalogue/set-edu-track")]
    [Authorize(Roles = "superadmin")]
    public async Task<IActionResult> SetEduTrack(SetEduTrackEnabledRequest req, CancellationToken ct)
    {
        var track = EducationTracks.Known(req.Track);
        if (track is null)
        {
            return BadRequest(new { error = "Choose schools, training or abroad." });
        }

        await WriteAsync(GroupSwitch.EduTrackKey(track), req.Enabled, ct);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task WriteAsync(string key, bool enabled, CancellationToken ct)
    {
        var row = await db.PlatformSettings.FindAsync([key], ct);
        if (row is null)
        {
            db.PlatformSettings.Add(new PlatformSetting
            {
                Key = key,
                Value = enabled ? "true" : "false",
                UpdatedBy = AccountId
            });
        }
        else
        {
            row.Value = enabled ? "true" : "false";
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = AccountId;
        }
    }
}
