using EstateHub.DataAccess.Context;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// The three kinds of Education business an owner chooses between when the
/// account is made (27 Nov 2026):
///
///   schools  — Schools, Colleges and Tuitions (playschools, schools, colleges,
///              universities, home and online tutors)
///   training — Training and Coaching (entrance and government exam coaching,
///              job training, placement consultants)
///   abroad   — Study Abroad (study-abroad consultancies, visa and immigration)
///
/// Each one is a set of the catalogue's Education sections. The owner may
/// choose services only from their own sections, may be only the kinds of
/// provider that fit, and sees the dashboard made for it. Stored on
/// <c>business.EduTrack</c>; null on a business from before the choice, whose
/// owner is asked once on the dashboard. Only the Super Admin changes it after.
/// </summary>
public static class EducationTracks
{
    public const string Schools = "schools";
    public const string Training = "training";
    public const string Abroad = "abroad";

    public const string SubSchool = "school";
    public const string SubCollege = "college";
    public const string SubTuitionCentre = "tuition-centre";
    public const string SubIndividualTutor = "individual-tutor";

    public static readonly (string Id, string Name)[] SubTypes =
    [
        (SubSchool, "School"),
        (SubCollege, "College / University"),
        (SubTuitionCentre, "Tuition Centre"),
        (SubIndividualTutor, "Individual Tutor"),
    ];

    public static string? KnownSubType(string? id)
    {
        var key = (id ?? "").Trim().ToLowerInvariant();
        return SubTypes.FirstOrDefault(s => s.Id == key).Id;
    }

    public static string SubTypeNameOf(string? id) =>
        SubTypes.FirstOrDefault(s => s.Id == KnownSubType(id)).Name ?? "School / College / Tuition";

    public sealed record Track(string Id, string Name, string[] Sections, string[] Kinds);

    public static readonly Track[] All =
    [
        new(Schools, "Schools, Colleges & Tuitions",
            ["Playschools", "Schools", "Colleges", "Tuitions"],
            ["playschool", "school", "college", "university", "home-tutor", "online-tutor"]),
        new(Training, "Training & Coaching",
            ["Entrance Exams", "Job Training", "Placement Consultants"],
            ["coaching", "training", "placement", "career"]),
        new(Abroad, "Study Abroad",
            ["Study Abroad", "Visa & Immigration"],
            ["study-abroad", "visa"]),
    ];

    public static Track? Find(string? id) =>
        All.FirstOrDefault(t => string.Equals(t.Id, (id ?? "").Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>A stored category, kept only when it is one of the three.</summary>
    public static string? Known(string? id) => Find(id)?.Id;

    public static string NameOf(string? id) => Find(id)?.Name ?? "Education";

    /// <summary>The category an Education section belongs to, or null for one outside all three.</summary>
    public static string? OfSection(string? section) =>
        All.FirstOrDefault(t => t.Sections.Contains(section ?? ""))?.Id;

    /// <summary>Whether a business in this category may be this kind of provider. Any kind when no category is stored.</summary>
    public static bool AllowsKind(string? track, string kind) =>
        Find(track) is not { } t || t.Kinds.Contains(kind);

    /// <summary>
    /// Why these catalogue categories cannot be added to a business in this
    /// Education category, or null when they can. Only Education categories
    /// are looked at; the business type rule deals with the rest.
    /// </summary>
    public static async Task<string?> StrayAsync(
        EstateHubContext db, string? track, IEnumerable<string> categoryIds, CancellationToken ct)
    {
        var t = Find(track);
        var ids = categoryIds.ToList();
        if (t is null || ids.Count == 0)
        {
            return null;
        }

        var rows = await db.ServiceCategories.AsNoTracking()
            .Where(c => ids.Contains(c.Id) && c.GroupId == FiveGroups.Education)
            .Select(c => new { c.Name, Section = c.Section!.Name })
            .ToListAsync(ct);

        var stray = rows.FirstOrDefault(r => !t.Sections.Contains(r.Section));
        return stray is null
            ? null
            : $"Your account is for {t.Name}. {stray.Name} ({stray.Section}) is under "
              + $"{NameOf(OfSection(stray.Section))}, so it cannot be added to this account.";
    }

    /// <summary>
    /// The category a business most likely is, from the Education services it
    /// already offers — used to pre-select the answer when an older owner is
    /// asked. Null when it offers none.
    /// </summary>
    public static async Task<string?> GuessAsync(EstateHubContext db, Guid businessId, CancellationToken ct)
    {
        var sections = await db.BusinessCategories.AsNoTracking()
            .Where(c => c.BusinessId == businessId && c.Category!.GroupId == FiveGroups.Education)
            .Select(c => c.Category!.Section!.Name)
            .ToListAsync(ct);

        var fromServices = sections
            .Select(OfSection)
            .Where(t => t is not null)
            .GroupBy(t => t)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .FirstOrDefault();
        if (fromServices is not null)
        {
            return fromServices;
        }

        // Nothing chosen yet: the kind on the profile, if one was saved.
        var kind = await db.EducationProfiles.AsNoTracking()
            .Where(p => p.BusinessId == businessId)
            .Select(p => p.Kind)
            .FirstOrDefaultAsync(ct);
        return All.FirstOrDefault(t => t.Kinds.Contains(kind ?? ""))?.Id;
    }
}
