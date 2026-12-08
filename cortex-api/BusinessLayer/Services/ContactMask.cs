using EstateHub.Utility.Dtos;

namespace EstateHub.BusinessLayer.Services;

/// <summary>
/// Blanks an owner's number out of anything a caller has not been let through
/// to.
///
/// This has to happen on the server. Hiding the number in the template only
/// hides it from someone who does not open the network tab — the JSON would
/// still carry it, and a listing page that ships the number it claims to be
/// protecting is not protecting anything. So the DTO goes out without it, and
/// the screen asks for it separately once permission exists.
/// </summary>
public static class ContactMask
{
    public static PropertyDto HidePhone(this PropertyDto d, IReadOnlySet<Guid> granted) =>
        granted.Contains(d.BusinessId) ? d : d with { OwnerPhone = "" };

    public static ServiceListingDto HidePhone(
        this ServiceListingDto d, IReadOnlySet<Guid> granted) =>
        granted.Contains(d.BusinessId) ? d : d with { OwnerPhone = "" };

    public static RoomListingDto HidePhone(this RoomListingDto d, IReadOnlySet<Guid> granted) =>
        granted.Contains(d.BusinessId) ? d : d with { OwnerPhone = null };

    /// <summary>
    /// A business profile carries both numbers, and they are granted
    /// separately, so each is checked against its own channel.
    /// </summary>
    public static BusinessDto HideContact(
        this BusinessDto d,
        IReadOnlySet<Guid> phoneGranted,
        IReadOnlySet<Guid> whatsappGranted) =>
        d with
        {
            Phone = phoneGranted.Contains(d.Id) ? d.Phone : null,
            Whatsapp = whatsappGranted.Contains(d.Id) ? d.Whatsapp : null
        };

    public static IReadOnlyList<PropertyDto> HidePhone(
        this IReadOnlyList<PropertyDto> rows, IReadOnlySet<Guid> granted) =>
        rows.Select(r => r.HidePhone(granted)).ToList();

    public static IReadOnlyList<ServiceListingDto> HidePhone(
        this IReadOnlyList<ServiceListingDto> rows, IReadOnlySet<Guid> granted) =>
        rows.Select(r => r.HidePhone(granted)).ToList();

    public static IReadOnlyList<RoomListingDto> HidePhone(
        this IReadOnlyList<RoomListingDto> rows, IReadOnlySet<Guid> granted) =>
        rows.Select(r => r.HidePhone(granted)).ToList();

    /// <summary>
    /// Takes the name and number of whoever sleeps in each bed out of a room.
    /// Those belong to the tenant, not the listing: a person browsing for a
    /// bed needs to know it is taken, never who took it. Only the business
    /// that lets the room (and an administrator) sees them.
    /// </summary>
    public static RoomListingDto HideOccupants(this RoomListingDto d) =>
        d with
        {
            Beds = d.Beds
                .Select(b => b with { OccupantName = null, OccupantPhone = null })
                .ToList()
        };

    public static IReadOnlyList<RoomListingDto> HideOccupants(
        this IReadOnlyList<RoomListingDto> rows) =>
        rows.Select(r => r.HideOccupants()).ToList();
}
