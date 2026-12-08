using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// Placements by year and success stories.
///
/// A college, university, coaching or training institute states its
/// placements year by year. The figures are the institution's own and are
/// shown as such; uploading proof asks the Super Admin to check them, and only
/// a checked year carries "Verified by CorHub". Any provider can add success
/// stories — a student placed, a client admitted abroad, a visa granted.
/// </summary>
public class EducationAdvancedService(EstateHubContext db, PushQueue push)
{
    private const int MaxYears = 15;
    private const int MaxStories = 60;

    /// <summary>The kinds of provider that place students in jobs.</summary>
    public static readonly string[] PlacementKinds = ["college", "university", "coaching", "training"];

    public static bool HasPlacements(string? kind) => kind is not null && PlacementKinds.Contains(kind);

    /* -------------------------------- reading ------------------------------ */

    /// <summary>A provider's placement years, newest first.</summary>
    /// <param name="forOwner">Adds the proof, the status and the Super Admin's note.</param>
    public async Task<List<EducationPlacementDto>> PlacementsAsync(Guid businessId, bool forOwner, CancellationToken ct)
    {
        var rows = await db.EducationPlacements.AsNoTracking()
            .Where(p => p.BusinessId == businessId)
            .OrderByDescending(p => p.Year)
            .ToListAsync(ct);
        return rows.Select(r => ToDto(r, forOwner)).ToList();
    }

    public async Task<List<EducationStoryDto>> StoriesAsync(Guid businessId, CancellationToken ct)
    {
        var rows = await db.EducationStories.AsNoTracking()
            .Where(s => s.BusinessId == businessId)
            .OrderByDescending(s => s.Year).ThenBy(s => s.SortOrder).ThenByDescending(s => s.CreatedAt)
            .ToListAsync(ct);
        return rows.Select(ToDto).ToList();
    }

    /* ------------------------------- placements ---------------------------- */

    public async Task<EducationService.Outcome<EducationPlacementDto>> SavePlacementAsync(
        Guid businessId, SaveEducationPlacementRequest req, CancellationToken ct)
    {
        var profile = await db.EducationProfiles.FirstOrDefaultAsync(p => p.BusinessId == businessId, ct);
        if (profile is null)
        {
            return Fail<EducationPlacementDto>("Choose what kind of provider you are first, under My institution.");
        }
        if (!HasPlacements(profile.Kind))
        {
            return Fail<EducationPlacementDto>(
                "Placements are for colleges, universities, coaching and training institutes. Add success stories instead.");
        }

        var thisYear = DateTime.UtcNow.Year;
        if (req.Year < 2000 || req.Year > thisYear + 1)
        {
            return Fail<EducationPlacementDto>($"Enter the year, from 2000 to {thisYear + 1}.");
        }
        if (req.TotalStudents is < 0 or > 1_000_000 || req.Placed is < 0 or > 1_000_000)
        {
            return Fail<EducationPlacementDto>("Enter the number of students as numbers.");
        }
        if (req.TotalStudents is not null && req.Placed is not null && req.Placed > req.TotalStudents)
        {
            return Fail<EducationPlacementDto>("The number placed cannot be more than the total number of students.");
        }
        if (req.PlacedPercent is < 0 or > 100)
        {
            return Fail<EducationPlacementDto>("Enter the percentage as a number from 0 to 100.");
        }

        decimal?[] packages = [req.HighestPackage, req.AveragePackage, req.LowestPackage];
        if (packages.Any(p => p is < 0 or > 9999))
        {
            return Fail<EducationPlacementDto>("Enter each package in lakhs a year, for example 6.5.");
        }
        if (req.HighestPackage is not null
            && ((req.AveragePackage is not null && req.AveragePackage > req.HighestPackage)
                || (req.LowestPackage is not null && req.LowestPackage > req.HighestPackage)))
        {
            return Fail<EducationPlacementDto>("The highest package cannot be less than the average or the lowest.");
        }
        if (req.AveragePackage is not null && req.LowestPackage is not null && req.LowestPackage > req.AveragePackage)
        {
            return Fail<EducationPlacementDto>("The lowest package cannot be more than the average.");
        }

        var percent = req.TotalStudents is > 0 && req.Placed is not null
            ? Math.Round(req.Placed.Value * 100m / req.TotalStudents.Value, 2)
            : req.PlacedPercent is null ? (decimal?)null : Math.Round(req.PlacedPercent.Value, 2);

        if (percent is null && req.Placed is null && req.HighestPackage is null && req.AveragePackage is null)
        {
            return Fail<EducationPlacementDto>(
                "Enter at least how many were placed, the placement percentage, or a package.");
        }

        EducationPlacement? row;
        if (req.Id is null)
        {
            if (await db.EducationPlacements.AnyAsync(p => p.BusinessId == businessId && p.Year == req.Year, ct))
            {
                return Fail<EducationPlacementDto>($"{req.Year} is already in your list. Edit that year instead.");
            }
            if (await db.EducationPlacements.CountAsync(p => p.BusinessId == businessId, ct) >= MaxYears)
            {
                return Fail<EducationPlacementDto>($"Up to {MaxYears} years can be listed. Remove an old one first.");
            }
            row = new EducationPlacement { BusinessId = businessId };
            db.EducationPlacements.Add(row);
        }
        else
        {
            row = await db.EducationPlacements.FirstOrDefaultAsync(p => p.Id == req.Id && p.BusinessId == businessId, ct);
            if (row is null)
            {
                return Fail<EducationPlacementDto>("That year is no longer in your list.");
            }
            if (row.Year != req.Year
                && await db.EducationPlacements.AnyAsync(p => p.BusinessId == businessId && p.Year == req.Year, ct))
            {
                return Fail<EducationPlacementDto>($"{req.Year} is already in your list.");
            }
        }

        var recruiters = Join(req.Recruiters, 60, 1500);
        var roles = Join(req.Roles, 40, 800);
        var proof = Clean(req.ProofUrl, 1024);
        if (proof is not null && !proof.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
        {
            return Fail<EducationPlacementDto>("Upload the proof as a file.");
        }

        // What was verified is these figures with this proof. Change either and it is unverified again.
        var changed = row.Year != req.Year
                      || row.TotalStudents != req.TotalStudents
                      || row.Placed != req.Placed
                      || row.PlacedPercent != percent
                      || row.HighestPackage != req.HighestPackage
                      || row.AveragePackage != req.AveragePackage
                      || row.LowestPackage != req.LowestPackage
                      || row.ProofUrl != proof;

        row.Year = req.Year;
        row.TotalStudents = req.TotalStudents;
        row.Placed = req.Placed;
        row.PlacedPercent = percent;
        row.HighestPackage = req.HighestPackage;
        row.AveragePackage = req.AveragePackage;
        row.LowestPackage = req.LowestPackage;
        row.Recruiters = recruiters;
        row.Roles = roles;
        row.InternshipNote = Clean(req.InternshipNote, 500);
        row.ProofUrl = proof;
        row.UpdatedAt = DateTimeOffset.UtcNow;

        if (changed || row.Status is "none" or "returned")
        {
            row.Status = proof is null ? "none" : "pending";
            row.VerifiedAt = null;
            row.VerifiedBy = null;
            if (row.Status == "pending")
            {
                row.ReviewNote = null;
            }
        }

        await db.SaveChangesAsync(ct);
        await RefreshLatestAsync(profile, ct);

        return EducationService.Outcome<EducationPlacementDto>.Ok(ToDto(row, forOwner: true));
    }

    public async Task<string?> RemovePlacementAsync(Guid businessId, Guid id, CancellationToken ct)
    {
        var row = await db.EducationPlacements.FirstOrDefaultAsync(p => p.Id == id && p.BusinessId == businessId, ct);
        if (row is null)
        {
            return "That year is no longer in your list.";
        }

        db.EducationPlacements.Remove(row);
        await db.SaveChangesAsync(ct);

        var profile = await db.EducationProfiles.FirstOrDefaultAsync(p => p.BusinessId == businessId, ct);
        if (profile is not null)
        {
            await RefreshLatestAsync(profile, ct);
        }
        return null;
    }

    /// <summary>
    /// Keeps the newest year's figure on the profile, so a results page can
    /// show it on the card and filter by "has placements" without reading years.
    /// </summary>
    private async Task RefreshLatestAsync(EducationProfile profile, CancellationToken ct)
    {
        var latest = await db.EducationPlacements.AsNoTracking()
            .Where(p => p.BusinessId == profile.BusinessId)
            .OrderByDescending(p => p.Year)
            .Select(p => new { p.Year, p.PlacedPercent })
            .FirstOrDefaultAsync(ct);

        profile.PlacementYear = latest?.Year;
        profile.PlacementPercent = latest?.PlacedPercent;
        await db.SaveChangesAsync(ct);
    }

    /* --------------------------------- stories ----------------------------- */

    public async Task<EducationService.Outcome<EducationStoryDto>> SaveStoryAsync(
        Guid businessId, SaveEducationStoryRequest req, CancellationToken ct)
    {
        if (!await db.EducationProfiles.AnyAsync(p => p.BusinessId == businessId, ct))
        {
            return Fail<EducationStoryDto>("Choose what kind of provider you are first, under My institution.");
        }

        var name = Clean(req.Name, 120);
        if (name is null || name.Length < 2)
        {
            return Fail<EducationStoryDto>("Enter the person's name.");
        }

        var organisation = Clean(req.Organisation, 160);
        var outcome = Clean(req.Outcome, 160);
        var text = Clean(req.Text, 1000);
        if (organisation is null && outcome is null && text is null)
        {
            return Fail<EducationStoryDto>("Say where they got to — the company or university, the result, or a few words.");
        }

        var thisYear = DateTime.UtcNow.Year;
        if (req.Year is not null && (req.Year < 1990 || req.Year > thisYear + 1))
        {
            return Fail<EducationStoryDto>($"Enter the year, from 1990 to {thisYear + 1}.");
        }

        var photo = Clean(req.PhotoUrl, 1024);
        if (photo is not null && !photo.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
        {
            return Fail<EducationStoryDto>("Upload the photo as a file.");
        }

        EducationStory? row;
        if (req.Id is null)
        {
            if (await db.EducationStories.CountAsync(s => s.BusinessId == businessId, ct) >= MaxStories)
            {
                return Fail<EducationStoryDto>($"Up to {MaxStories} stories can be listed. Remove an old one first.");
            }
            var last = await db.EducationStories
                .Where(s => s.BusinessId == businessId)
                .Select(s => (int?)s.SortOrder)
                .MaxAsync(ct);
            row = new EducationStory { BusinessId = businessId, SortOrder = (last ?? -1) + 1 };
            db.EducationStories.Add(row);
        }
        else
        {
            row = await db.EducationStories.FirstOrDefaultAsync(s => s.Id == req.Id && s.BusinessId == businessId, ct);
            if (row is null)
            {
                return Fail<EducationStoryDto>("That story is no longer in your list.");
            }
        }

        row.Name = name;
        row.Course = Clean(req.Course, 160);
        row.Organisation = organisation;
        row.Outcome = outcome;
        row.PhotoUrl = photo;
        row.Text = text;
        row.Year = req.Year;

        await db.SaveChangesAsync(ct);
        return EducationService.Outcome<EducationStoryDto>.Ok(ToDto(row));
    }

    public async Task<string?> RemoveStoryAsync(Guid businessId, Guid id, CancellationToken ct)
    {
        var row = await db.EducationStories.FirstOrDefaultAsync(s => s.Id == id && s.BusinessId == businessId, ct);
        if (row is null)
        {
            return "That story is no longer in your list.";
        }

        db.EducationStories.Remove(row);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /* ------------------------------ the Super Admin ------------------------ */

    /// <param name="filter">"pending" for the ones waiting; anything else for every year that has proof or a decision.</param>
    public async Task<List<AdminPlacementDto>> AdminPlacementsAsync(string? filter, CancellationToken ct)
    {
        var rows =
            from pl in db.EducationPlacements.AsNoTracking()
            join p in db.EducationProfiles.AsNoTracking() on pl.BusinessId equals p.BusinessId
            join b in db.Businesses.AsNoTracking() on pl.BusinessId equals b.Id
            select new { pl, p.Kind, p.CityId, b.TradeName };

        rows = (filter ?? "").Trim().ToLowerInvariant() == "pending"
            ? rows.Where(x => x.pl.Status == "pending")
            : rows.Where(x => x.pl.Status != "none");

        var list = await rows.OrderByDescending(x => x.pl.UpdatedAt).Take(500).ToListAsync(ct);

        var cityIds = list.Select(x => x.CityId).Distinct().ToList();
        var cities = await db.Cities.AsNoTracking()
            .Where(c => cityIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        return list.Select(x => new AdminPlacementDto(
            x.pl.Id,
            x.pl.BusinessId,
            x.TradeName,
            EducationKinds.NameOf(x.Kind),
            cities.GetValueOrDefault(x.CityId),
            x.pl.Year,
            x.pl.TotalStudents,
            x.pl.Placed,
            x.pl.PlacedPercent,
            x.pl.HighestPackage,
            x.pl.AveragePackage,
            x.pl.LowestPackage,
            Split(x.pl.Recruiters),
            x.pl.ProofUrl,
            x.pl.Status,
            x.pl.ReviewNote,
            x.pl.UpdatedAt)).ToList();
    }

    /// <summary>Marks a year verified, or sends it back saying what is missing. The owner is told.</summary>
    public async Task<string?> AdminVerifyAsync(PlacementVerifyRequest req, Guid? actorId, CancellationToken ct)
    {
        var row = await db.EducationPlacements.FirstOrDefaultAsync(p => p.Id == req.Id, ct);
        if (row is null)
        {
            return "That placement year no longer exists.";
        }

        var note = Clean(req.Note, 300);
        if (req.Verified)
        {
            if (row.ProofUrl is null)
            {
                return "There is no proof to verify. The owner has to upload it first.";
            }
            row.Status = "verified";
            row.VerifiedAt = DateTimeOffset.UtcNow;
            row.VerifiedBy = actorId;
            row.ReviewNote = null;
        }
        else
        {
            if (note is null || note.Length < 5)
            {
                return "Say what is missing or wrong, so the owner can fix it.";
            }
            row.Status = "returned";
            row.VerifiedAt = null;
            row.VerifiedBy = null;
            row.ReviewNote = note;
        }
        await db.SaveChangesAsync(ct);

        var ownerId = await db.Businesses.AsNoTracking()
            .Where(b => b.Id == row.BusinessId)
            .Select(b => (Guid?)b.OwnerId)
            .FirstOrDefaultAsync(ct);
        if (ownerId is not null)
        {
            push.Enqueue(new PushNote(
                ownerId.Value,
                req.Verified ? $"Placements {row.Year} verified" : $"Placements {row.Year} sent back",
                PushQueue.Preview(req.Verified
                    ? $"CorHub checked your {row.Year} placement proof. The year now shows \"Verified by CorHub\"."
                    : $"CorHub could not verify your {row.Year} placements: {note}"),
                "/owner/education/placements",
                $"placement-{row.Id}"));
        }

        return null;
    }

    /* --------------------------------- helpers ----------------------------- */

    public static EducationPlacementDto ToDto(EducationPlacement r, bool forOwner)
    {
        var dto = new EducationPlacementDto(
            r.Id, r.Year, r.TotalStudents, r.Placed, r.PlacedPercent,
            r.HighestPackage, r.AveragePackage, r.LowestPackage,
            Split(r.Recruiters), Split(r.Roles), r.InternshipNote,
            r.Status == "verified");

        return forOwner
            ? dto with { ProofUrl = r.ProofUrl, Status = r.Status, ReviewNote = r.ReviewNote }
            : dto;
    }

    public static EducationStoryDto ToDto(EducationStory s) =>
        new(s.Id, s.Name, s.Course, s.Organisation, s.Outcome, s.PhotoUrl, s.Text, s.Year);

    private static EducationService.Outcome<T> Fail<T>(string error) => EducationService.Outcome<T>.Fail(error);

    private static string? Clean(string? text, int max)
    {
        var t = (text ?? "").Trim();
        return t.Length == 0 ? null : t.Length <= max ? t : t[..max];
    }

    /// <summary>A list kept one per line: trimmed, without repeats, capped.</summary>
    private static string? Join(IEnumerable<string?>? items, int most, int max)
    {
        if (items is null)
        {
            return null;
        }
        var clean = items
            .Select(i => (i ?? "").Replace('\n', ' ').Replace('\r', ' ').Trim())
            .Where(i => i.Length > 0)
            .Select(i => i.Length <= 120 ? i : i[..120])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(most)
            .ToList();
        var text = string.Join('\n', clean);
        return text.Length == 0 ? null : text.Length <= max ? text : text[..max];
    }

    private static IReadOnlyList<string> Split(string? stored) =>
        string.IsNullOrWhiteSpace(stored)
            ? []
            : stored.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
