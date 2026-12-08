using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <inheritdoc cref="IRoomService"/>
public class RoomService(
    EstateHubContext db,
    MediaStorageOptions? media = null,
    PushQueue? push = null) : IRoomService
{
    /// <summary>The most beds one listing can carry — a room, not a building.</summary>
    private const int MaxBeds = 20;

    private IQueryable<RoomListing> Full => db.RoomListings
        .Include(r => r.Business)
        .Include(r => r.City)
        .Include(r => r.Beds)
        .Include(r => r.Amenities)
        .Include(r => r.Images)
        .AsSplitQuery();

    /* -------------------------------- reading ------------------------------ */

    public async Task<IReadOnlyList<RoomListingDto>> BrowseAsync(
        string? cityId,
        string? roomType,
        string? gender,
        decimal? maxRent,
        bool onlyWithBeds,
        string? term,
        CancellationToken ct)
    {
        // Rooms belong to home services; while that group is stopped nobody
        // browsing sees them. The owner's rooms themselves are left alone.
        if (await GroupSwitch.RoomsStoppedAsync(db, ct))
        {
            return [];
        }

        // Only while the owner's trial or paid plan is running.
        var liveOwners = OwnerVisibility.LiveBusinessIds(db);
        var query = Full.AsNoTracking()
            .Where(r => r.Status == ModerationStatus.Approved && r.State == ListingState.Live)
            .Where(r => liveOwners.Contains(r.BusinessId));

        if (!string.IsNullOrWhiteSpace(cityId))
        {
            query = query.Where(r => r.CityId == cityId);
        }
        if (Enum.TryParse<RoomType>(roomType, ignoreCase: true, out var type))
        {
            query = query.Where(r => r.RoomType == type);
        }
        if (Enum.TryParse<GenderPolicy>(gender, ignoreCase: true, out var who) && who != GenderPolicy.Anyone)
        {
            // A room open to anyone suits everybody, so it stays in the results.
            query = query.Where(r => r.Gender == who || r.Gender == GenderPolicy.Anyone);
        }
        if (maxRent is > 0)
        {
            query = query.Where(r => r.RentPerBed <= maxRent);
        }
        if (onlyWithBeds)
        {
            query = query.Where(r => r.Beds.Any(b => b.Status == BedStatus.Available));
        }
        if (!string.IsNullOrWhiteSpace(term))
        {
            // What somebody types is the room, the building or the area — and
            // often the kind of place ("pg", "hostel"), so that counts too.
            var q = term.Trim();
            var kind = Enum.TryParse<RoomType>(q.Replace(" ", ""), ignoreCase: true, out var k)
                ? (RoomType?)k
                : null;

            query = query.Where(r =>
                EF.Functions.Like(r.Title, $"%{q}%") ||
                (r.PropertyName != null && EF.Functions.Like(r.PropertyName, $"%{q}%")) ||
                (r.Locality != null && EF.Functions.Like(r.Locality, $"%{q}%")) ||
                EF.Functions.Like(r.City!.Name, $"%{q}%") ||
                r.Amenities.Any(a => EF.Functions.Like(a.Amenity, $"%{q}%")) ||
                (kind != null && r.RoomType == kind));
        }

        var rows = await query.OrderByDescending(r => r.CreatedAt).ToListAsync(ct);
        return rows.Select(ToDto).ToList();
    }

    public async Task<RoomCountsDto> CountsAsync(string? cityId, CancellationToken ct)
    {
        if (await GroupSwitch.RoomsStoppedAsync(db, ct))
        {
            return new RoomCountsDto(0, 0, 0, 0);
        }

        var liveOwners = OwnerVisibility.LiveBusinessIds(db);
        var query = db.RoomListings
            .Include(r => r.Beds)
            .AsNoTracking()
            .Where(r => r.Status == ModerationStatus.Approved && r.State == ListingState.Live)
            .Where(r => liveOwners.Contains(r.BusinessId));

        if (!string.IsNullOrWhiteSpace(cityId))
        {
            query = query.Where(r => r.CityId == cityId);
        }

        var rooms = await query.ToListAsync(ct);

        return new RoomCountsDto(
            rooms.Count,
            rooms.Sum(r => r.Beds.Count),
            rooms.Sum(r => r.Beds.Count(b => b.Status == BedStatus.Available)),
            // A hostel is several rooms under one name; count the names.
            rooms.Select(r => r.PropertyName)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count());
    }

    public async Task<RoomListingDto?> GetAsync(
        Guid id, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var row = await Full.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (row is null)
        {
            return null;
        }

        var open = row.Status == ModerationStatus.Approved
                   && row.State == ListingState.Live
                   && !await GroupSwitch.RoomsStoppedAsync(db, ct)
                   && await OwnerVisibility.IsLiveAsync(db, row.BusinessId, ct);
        return !open && !isSuperAdmin && row.BusinessId != businessId ? null : ToDto(row);
    }

    public async Task<IReadOnlyList<RoomListingDto>> MineAsync(Guid businessId, CancellationToken ct)
    {
        var rows = await Full.AsNoTracking()
            .Where(r => r.BusinessId == businessId)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(ct);

        return rows.Select(ToDto).ToList();
    }

    /* -------------------------------- writing ------------------------------ */

    public async Task<Result<RoomListingDto>> CreateAsync(
        CreateRoomRequest req, Guid businessId, CancellationToken ct)
    {
        var parsed = await ParseAsync(
            req.Title, req.RoomType, req.Gender, req.CityId, req.RentPerBed, req.Images, ct);

        if (parsed.Error is not null)
        {
            return Result<RoomListingDto>.Invalid(parsed.Error);
        }
        if (req.Beds is < 1 or > MaxBeds)
        {
            return Result<RoomListingDto>.Invalid($"A room has between one and {MaxBeds} beds.");
        }
        if (await GroupSwitch.RoomsStoppedAsync(db, ct))
        {
            return Result<RoomListingDto>.Invalid(
                "CorHub has paused Room Sharing & PG for now, so no new rooms can be listed.");
        }

        var room = new RoomListing
        {
            BusinessId = businessId,
            Title = req.Title.Trim(),
            PropertyName = Blank(req.PropertyName),
            RoomType = parsed.Type,
            Gender = parsed.Gender,
            CityId = req.CityId,
            Locality = Blank(req.Locality),
            Address = Blank(req.Address),
            Lat = req.Lat,
            Lng = req.Lng,
            RentPerBed = req.RentPerBed,
            Deposit = req.Deposit is > 0 ? req.Deposit : null,
            NoticeDays = req.NoticeDays,
            MealsIncluded = req.MealsIncluded,
            Description = Blank(req.Description),
            Rules = Blank(req.Rules),
            // No approval step: a room is live the moment it is listed.
            Status = ModerationStatus.Approved,
            ReviewedAt = DateTimeOffset.UtcNow,
            State = ListingState.Live
        };

        // Every bed starts free. The owner marks the taken ones afterwards,
        // which is also how they keep it current from then on.
        for (var i = 1; i <= req.Beds; i++)
        {
            room.Beds.Add(new RoomBed { Label = $"Bed {i}", SortOrder = i - 1 });
        }

        Fill(room, req.Amenities, req.Images);

        db.RoomListings.Add(room);
        await db.SaveChangesAsync(ct);

        // Live straight away, so the people browsing that city hear about it.
        await NewListing.AnnounceAsync(
            db, push, businessId, room.CityId, "room", room.Title, $"/room/{room.Id}", ct);

        return Result<RoomListingDto>.Success(await ReloadAsync(room.Id, ct));
    }

    public async Task<Result<RoomListingDto>> UpdateAsync(
        UpdateRoomRequest req, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var room = await Owned(req.RoomId, businessId, isSuperAdmin, ct);
        if (room is null)
        {
            return Result<RoomListingDto>.NotFound("That room is no longer listed.");
        }

        var parsed = await ParseAsync(
            req.Title, req.RoomType, req.Gender, req.CityId, req.RentPerBed, req.Images, ct);

        if (parsed.Error is not null)
        {
            return Result<RoomListingDto>.Invalid(parsed.Error);
        }

        room.Title = req.Title.Trim();
        room.PropertyName = Blank(req.PropertyName);
        room.RoomType = parsed.Type;
        room.Gender = parsed.Gender;
        room.CityId = req.CityId;
        room.Locality = Blank(req.Locality);
        room.Address = Blank(req.Address);
        room.Lat = req.Lat;
        room.Lng = req.Lng;
        room.RentPerBed = req.RentPerBed;
        room.Deposit = req.Deposit is > 0 ? req.Deposit : null;
        room.NoticeDays = req.NoticeDays;
        room.MealsIncluded = req.MealsIncluded;
        room.Description = Blank(req.Description);
        room.Rules = Blank(req.Rules);
        room.UpdatedAt = DateTimeOffset.UtcNow;

        // No approval step: an owner's edit is live straight away.
        room.Status = ModerationStatus.Approved;
        room.RejectionReason = null;

        var oldMedia = room.Images.Select(i => i.MediaId).ToList();

        db.RoomAmenities.RemoveRange(room.Amenities);
        db.RoomImages.RemoveRange(room.Images);
        room.Amenities.Clear();
        room.Images.Clear();
        Fill(room, req.Amenities, req.Images);

        await db.SaveChangesAsync(ct);

        // Photos the owner took off are no longer needed on disk.
        await MediaCleanup.PurgeUnusedAsync(db, media, oldMedia, room.BusinessId, ct);

        return Result<RoomListingDto>.Success(await ReloadAsync(room.Id, ct));
    }

    public async Task<Result<RoomListingDto>> SetStateAsync(
        Guid id, ListingState state, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var room = await Owned(id, businessId, isSuperAdmin, ct);
        if (room is null)
        {
            return Result<RoomListingDto>.NotFound("That room is no longer listed.");
        }
        if (state is not (ListingState.Live or ListingState.Removed))
        {
            return Result<RoomListingDto>.Invalid(
                "A room is either listed or taken down — it is not sold or rented as a whole.");
        }

        room.State = state;
        room.StateChangedAt = DateTimeOffset.UtcNow;
        room.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return Result<RoomListingDto>.Success(await ReloadAsync(id, ct));
    }

    public async Task<Result<bool>> DeleteAsync(
        Guid id, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var room = await Owned(id, businessId, isSuperAdmin, ct);
        if (room is null)
        {
            return Result<bool>.NotFound("That room is no longer listed.");
        }

        // Conversations about it are kept and detached, not deleted.
        await db.MessageThreads
            .Where(t => t.RoomId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RoomId, (Guid?)null), ct);

        var photos = room.Images.Select(i => i.MediaId).ToList();

        db.RoomListings.Remove(room);
        await db.SaveChangesAsync(ct);

        // The room's photographs go with it, unless something else uses them.
        await MediaCleanup.PurgeUnusedAsync(db, media, photos, room.BusinessId, ct);
        return Result<bool>.Success(true);
    }

    /* ------------------------------ moderation ----------------------------- */

    public async Task<IReadOnlyList<RoomListingDto>> AllAsync(string? status, CancellationToken ct)
    {
        var query = Full.AsNoTracking();

        if (Enum.TryParse<ModerationStatus>(status, ignoreCase: true, out var wanted))
        {
            query = query.Where(r => r.Status == wanted);
        }

        // Pending first: the queue exists to be cleared.
        var rows = await query
            .OrderBy(r => r.Status == ModerationStatus.Pending ? 0 : 1)
            .ThenByDescending(r => r.CreatedAt)
            .ToListAsync(ct);

        return rows.Select(ToDto).ToList();
    }

    public async Task<Result<RoomListingDto>> ModerateAsync(
        Guid id, ModerationStatus status, string? reason, Guid actorId, CancellationToken ct)
    {
        var problem = Moderation.Problem(status, reason);
        if (problem is not null)
        {
            return Result<RoomListingDto>.Invalid(problem);
        }

        var room = await db.RoomListings.FindAsync([id], ct);
        if (room is null)
        {
            return Result<RoomListingDto>.NotFound("That room is no longer listed.");
        }

        Moderation.Apply(db, room, ModeratedEntity.Room, id, status, reason, actorId);
        await db.SaveChangesAsync(ct);

        return Result<RoomListingDto>.Success(await ReloadAsync(id, ct));
    }

    public Task<ModerationCountsDto> ModerationCountsAsync(Guid businessId, CancellationToken ct) =>
        Moderation.CountAsync(db.RoomListings.Where(r => r.BusinessId == businessId), ct);

    /* --------------------------------- beds -------------------------------- */

    public async Task<Result<RoomListingDto>> SetBedStatusAsync(
        SetBedStatusRequest req, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var bed = await db.RoomBeds.FirstOrDefaultAsync(b => b.Id == req.BedId, ct);
        if (bed is null)
        {
            return Result<RoomListingDto>.NotFound("That bed no longer exists.");
        }

        var room = await Owned(bed.RoomListingId, businessId, isSuperAdmin, ct);
        if (room is null)
        {
            return Result<RoomListingDto>.Forbidden("That room belongs to another business.");
        }
        if (!Enum.TryParse<BedStatus>(req.Status, ignoreCase: true, out var status))
        {
            return Result<RoomListingDto>.Invalid("A bed is available, reserved or occupied.");
        }
        if (req.Rent is <= 0)
        {
            return Result<RoomListingDto>.Invalid("A bed's rent cannot be zero or less.");
        }

        bed.Status = status;
        bed.Rent = req.Rent;
        bed.UpdatedAt = DateTimeOffset.UtcNow;

        if (status == BedStatus.Available)
        {
            // A free bed has nobody in it, so the occupant details go with it.
            bed.OccupantName = null;
            bed.OccupantPhone = null;
            bed.OccupiedFrom = null;
            bed.AvailableFrom = null;
        }
        else
        {
            bed.OccupantName = Blank(req.OccupantName);
            bed.OccupantPhone = Blank(req.OccupantPhone);
            bed.OccupiedFrom ??= DateOnly.FromDateTime(DateTime.UtcNow);
            // When it is expected back, so a searcher can wait for it.
            bed.AvailableFrom = req.AvailableFrom;
        }

        room.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return Result<RoomListingDto>.Success(await ReloadAsync(room.Id, ct));
    }

    public async Task<Result<RoomListingDto>> AddBedsAsync(
        Guid roomId, int count, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var room = await Owned(roomId, businessId, isSuperAdmin, ct);
        if (room is null)
        {
            return Result<RoomListingDto>.NotFound("That room is no longer listed.");
        }
        if (count < 1)
        {
            return Result<RoomListingDto>.Invalid("Add at least one bed.");
        }
        if (room.Beds.Count + count > MaxBeds)
        {
            return Result<RoomListingDto>.Invalid(
                $"{MaxBeds} beds is the most one room can hold. List a second room instead.");
        }

        var next = room.Beds.Count == 0 ? 0 : room.Beds.Max(b => b.SortOrder) + 1;
        for (var i = 0; i < count; i++)
        {
            db.RoomBeds.Add(new RoomBed
            {
                RoomListingId = room.Id,
                Label = $"Bed {next + i + 1}",
                SortOrder = next + i
            });
        }

        room.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return Result<RoomListingDto>.Success(await ReloadAsync(room.Id, ct));
    }

    public async Task<Result<RoomListingDto>> RemoveBedAsync(
        long bedId, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var bed = await db.RoomBeds.FirstOrDefaultAsync(b => b.Id == bedId, ct);
        if (bed is null)
        {
            return Result<RoomListingDto>.NotFound("That bed no longer exists.");
        }

        var room = await Owned(bed.RoomListingId, businessId, isSuperAdmin, ct);
        if (room is null)
        {
            return Result<RoomListingDto>.Forbidden("That room belongs to another business.");
        }
        if (bed.Status != BedStatus.Available)
        {
            return Result<RoomListingDto>.Invalid(
                "Somebody is in that bed. Mark it available first, then remove it.");
        }
        if (room.Beds.Count <= 1)
        {
            return Result<RoomListingDto>.Invalid(
                "A room needs at least one bed. Take the whole room down instead.");
        }

        db.RoomBeds.Remove(bed);
        room.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return Result<RoomListingDto>.Success(await ReloadAsync(room.Id, ct));
    }

    /* -------------------------------- helpers ------------------------------ */

    private readonly record struct Parsed(RoomType Type, GenderPolicy Gender, string? Error);

    private async Task<Parsed> ParseAsync(
        string title,
        string roomType,
        string gender,
        string cityId,
        decimal rent,
        List<string>? images,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length < 6)
        {
            return new Parsed(default, default, "Give the room a title of at least six characters.");
        }
        if (!Enum.TryParse<RoomType>(roomType, ignoreCase: true, out var type))
        {
            return new Parsed(default, default, "Type must be pg, hostel, sharedflat or privateroom.");
        }
        if (!Enum.TryParse<GenderPolicy>(gender, ignoreCase: true, out var who))
        {
            return new Parsed(type, default, "Say who the beds are for: anyone, men or women.");
        }
        if (rent <= 0)
        {
            return new Parsed(type, who, "Enter the rent per bed.");
        }
        if (!await db.Cities.AnyAsync(c => c.Id == cityId, ct))
        {
            return new Parsed(type, who, "No such city.");
        }
        if (images is { Count: > 10 })
        {
            return new Parsed(type, who, "Ten photographs is the most a room can carry.");
        }

        return new Parsed(type, who, null);
    }

    private async Task<RoomListing?> Owned(
        Guid id, Guid? businessId, bool isSuperAdmin, CancellationToken ct)
    {
        var row = await Full.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (row is null)
        {
            return null;
        }
        return !isSuperAdmin && row.BusinessId != businessId ? null : row;
    }

    private static void Fill(RoomListing room, List<string>? amenities, List<string>? images)
    {
        foreach (var a in (amenities ?? [])
                     .Where(a => !string.IsNullOrWhiteSpace(a))
                     .Select(a => a.Trim())
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            room.Amenities.Add(new RoomAmenity { Amenity = a });
        }

        var order = 0;
        foreach (var url in (images ?? []).Where(u => !string.IsNullOrWhiteSpace(u)))
        {
            var (stored, mediaId) = MediaCleanup.Normalise(url);
            room.Images.Add(new RoomImage
            {
                Url = stored,
                MediaId = mediaId,
                SortOrder = order++
            });
        }
    }

    private async Task<RoomListingDto> ReloadAsync(Guid id, CancellationToken ct) =>
        ToDto(await Full.AsNoTracking().FirstAsync(r => r.Id == id, ct));

    private static RoomListingDto ToDto(RoomListing r)
    {
        var beds = r.Beds.OrderBy(b => b.SortOrder).ToList();

        return new RoomListingDto(
            r.Id,
            r.BusinessId,
            r.Business?.TradeName ?? "",
            r.Business?.Phone,
            r.Title,
            r.PropertyName,
            r.RoomType.ToString().ToLowerInvariant(),
            r.Gender.ToString().ToLowerInvariant(),
            r.CityId,
            r.City?.Name ?? r.CityId,
            r.Locality,
            r.Address,
            r.Lat,
            r.Lng,
            r.RentPerBed,
            $"₹{r.RentPerBed:N0}/bed",
            r.Deposit,
            r.NoticeDays,
            r.MealsIncluded,
            r.Description,
            r.Rules,
            r.Status.ToString().ToLowerInvariant(),
            r.State.ToString().ToLowerInvariant(),
            beds.Count,
            beds.Count(b => b.Status == BedStatus.Available),
            beds.Count(b => b.Status == BedStatus.Reserved),
            beds.Count(b => b.Status == BedStatus.Occupied),
            beds
                .Select(b => new BedDto(
                    b.Id,
                    b.Label,
                    b.Status.ToString().ToLowerInvariant(),
                    b.OccupantName,
                    b.OccupantPhone,
                    b.AvailableFrom,
                    // A bed's own rate wins; otherwise the room's.
                    b.Rent ?? r.RentPerBed,
                    b.SortOrder))
                .ToList(),
            r.Amenities.Select(a => a.Amenity).ToList(),
            r.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).ToList(),
            r.ReviewedAt,
            r.RejectionReason,
            r.CreatedAt);
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
