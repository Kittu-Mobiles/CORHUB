using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// Rooms let by the bed: PGs, hostels, shared flats.
///
/// The unit here is a bed, not the room. A room with three beds and two taken
/// is still listed, still searchable, and shows one bed going — which is the
/// thing a person looking for a place actually wants to know.
/// </summary>
public interface IRoomService
{
    /// <summary>
    /// What someone looking for a bed browses. `onlyWithBeds` — the default —
    /// hides rooms that are completely full, because a listing with nothing
    /// free wastes the reader's time. `term` searches the words a person
    /// actually types: the room, the building, the area.
    /// </summary>
    Task<IReadOnlyList<RoomListingDto>> BrowseAsync(
        string? cityId,
        string? roomType,
        string? gender,
        decimal? maxRent,
        bool onlyWithBeds,
        string? term,
        CancellationToken ct);

    /// <summary>Rooms, beds and free beds in a city — the headline figures.</summary>
    Task<RoomCountsDto> CountsAsync(string? cityId, CancellationToken ct);

    Task<RoomListingDto?> GetAsync(Guid id, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /// <summary>Everything the calling business lets out, at any state.</summary>
    Task<IReadOnlyList<RoomListingDto>> MineAsync(Guid businessId, CancellationToken ct);

    Task<Result<RoomListingDto>> CreateAsync(
        CreateRoomRequest req, Guid businessId, CancellationToken ct);

    Task<Result<RoomListingDto>> UpdateAsync(
        UpdateRoomRequest req, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /// <summary>Takes a room off the market, or puts it back.</summary>
    Task<Result<RoomListingDto>> SetStateAsync(
        Guid id, ListingState state, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /* --------------------------------- beds -------------------------------- */

    /// <summary>
    /// Marks one bed free, held or taken. This is the everyday action — a
    /// tenant moves in, a tenant leaves — so it is one call, not an edit of
    /// the whole listing.
    /// </summary>
    Task<Result<RoomListingDto>> SetBedStatusAsync(
        SetBedStatusRequest req, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    Task<Result<RoomListingDto>> AddBedsAsync(
        Guid roomId, int count, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /// <summary>Removes a bed. Refused while somebody is in it.</summary>
    Task<Result<RoomListingDto>> RemoveBedAsync(
        long bedId, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    Task<Result<bool>> DeleteAsync(Guid id, Guid? businessId, bool isSuperAdmin, CancellationToken ct);

    /* ------------------------------ moderation ----------------------------- */

    /// <summary>Every room on the platform, for the approval queue.</summary>
    Task<IReadOnlyList<RoomListingDto>> AllAsync(string? status, CancellationToken ct);

    /// <summary>
    /// Approves or rejects a room. Until it is approved nobody browsing sees
    /// it, the same rule properties and service listings live under.
    /// </summary>
    Task<Result<RoomListingDto>> ModerateAsync(
        Guid id, ModerationStatus status, string? reason, Guid actorId, CancellationToken ct);

    /// <summary>
    /// How one business's rooms split across pending, approved and rejected.
    /// </summary>
    Task<ModerationCountsDto> ModerationCountsAsync(Guid businessId, CancellationToken ct);
}
