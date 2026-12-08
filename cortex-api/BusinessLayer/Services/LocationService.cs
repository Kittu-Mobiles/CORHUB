using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using EstateHub.Utility.Enums;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.BusinessLayer.Services;

/// <inheritdoc cref="ILocationService"/>
public class LocationService(EstateHubContext db, ExchangeRateService rates) : ILocationService
{
    /* -------------------------------- reading ------------------------------ */

    public async Task<IReadOnlyList<CityRowDto>> ServiceableCitiesAsync(
        bool withServicesOnly, CancellationToken ct)
    {
        var rows = await CityRowsAsync(null, ct);

        // Reachable means every level above it is running too.
        var live = rows.Where(c => c.Active && c.Reachable);

        return withServicesOnly
            ? live.Where(c => c.ServiceListings > 0 || c.Properties > 0).ToList()
            : live.ToList();
    }

    public async Task<IReadOnlyList<CountryDto>> CountriesAsync(bool activeOnly, CancellationToken ct)
    {
        var countries = await db.Countries.AsNoTracking().OrderBy(c => c.SortOrder).ToListAsync(ct);
        var states = await db.States.AsNoTracking().ToListAsync(ct);
        var cities = await db.Cities.AsNoTracking().ToListAsync(ct);

        var query = activeOnly ? countries.Where(c => c.IsActive) : countries;

        return query
            .Select(c =>
            {
                var mine = states.Where(s => s.CountryId == c.Id).ToList();
                var ids = mine.Select(s => s.Id).ToHashSet();
                var inCountry = cities.Where(x => x.StateId != null && ids.Contains(x.StateId)).ToList();

                return new CountryDto(
                    c.Id, c.Name, c.Code, c.Currency, c.IsActive, c.SortOrder,
                    mine.Count,
                    mine.Count(s => s.IsActive),
                    inCountry.Count,
                    inCountry.Count(x => x.IsActive))
                {
                    Rate = c.RateFromInr,
                    RateUpdatedAt = c.RateUpdatedAt,
                    ChargeCurrency = c.Currency is null ? null : CurrencyRules.ChargeCurrency(c.Currency),
                    CurrencySupported = c.Currency is null || CurrencyRules.Razorpay.Contains(c.Currency),
                };
            })
            .ToList();
    }

    public async Task<IReadOnlyList<StateDto>> StatesAsync(
        string? countryId, bool activeOnly, CancellationToken ct)
    {
        var query = db.States.Include(s => s.Country).AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(countryId))
        {
            query = query.Where(s => s.CountryId == countryId);
        }
        if (activeOnly)
        {
            query = query.Where(s => s.IsActive && s.Country!.IsActive);
        }

        var states = await query.OrderBy(s => s.SortOrder).ToListAsync(ct);
        var cities = await db.Cities.AsNoTracking().ToListAsync(ct);

        return states
            .Select(s =>
            {
                var mine = cities.Where(c => c.StateId == s.Id).ToList();
                return new StateDto(
                    s.Id, s.CountryId, s.Country?.Name ?? s.CountryId, s.Name,
                    s.IsActive, s.SortOrder, mine.Count, mine.Count(c => c.IsActive));
            })
            .ToList();
    }

    public async Task<IReadOnlyList<CityRowDto>> CitiesAsync(
        string? stateId, bool activeOnly, CancellationToken ct)
    {
        var rows = await CityRowsAsync(stateId, ct);
        return activeOnly ? rows.Where(c => c.Active && c.Reachable).ToList() : rows;
    }

    /// <summary>
    /// Every city with what is actually on offer there. One pass, because the
    /// admin screen and the user's picker both want the same numbers.
    /// </summary>
    private async Task<List<CityRowDto>> CityRowsAsync(string? stateId, CancellationToken ct)
    {
        var query = db.Cities
            .Include(c => c.StateRef)!.ThenInclude(s => s!.Country)
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(stateId))
        {
            query = query.Where(c => c.StateId == stateId);
        }

        var cities = await query.OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(ct);

        var businesses = await db.BusinessCities
            .GroupBy(b => b.CityId)
            .Select(g => new { CityId = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var listings = await db.ServiceListings
            .Where(l => l.Status == ModerationStatus.Approved && l.State == ListingState.Live)
            .GroupBy(l => l.CityId)
            .Select(g => new { CityId = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var properties = await db.Properties
            .Where(p => p.Status == ModerationStatus.Approved && p.State == ListingState.Live)
            .GroupBy(p => p.CityId)
            .Select(g => new { CityId = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        return cities
            .Select(c => new CityRowDto(
                c.Id,
                c.Name,
                c.StateId,
                c.StateRef?.Name ?? c.State,
                c.StateRef?.CountryId,
                c.StateRef?.Country?.Name,
                c.Landmark,
                c.IsActive,
                c.SortOrder,
                // A city under a stopped state or country is unreachable even
                // if its own switch is on. Saying so beats a silent absence.
                (c.StateRef?.IsActive ?? true) && (c.StateRef?.Country?.IsActive ?? true),
                businesses.FirstOrDefault(x => x.CityId == c.Id)?.Count ?? 0,
                listings.FirstOrDefault(x => x.CityId == c.Id)?.Count ?? 0,
                properties.FirstOrDefault(x => x.CityId == c.Id)?.Count ?? 0) { PhotoUrl = c.PhotoUrl })
            .ToList();
    }

    /* -------------------------------- writing ------------------------------ */

    public async Task<Result<CountryDto>> SaveCountryAsync(
        SaveCountryRequest req, CancellationToken ct)
    {
        // A new one arrives with no id at all — blank or null — and takes its
        // slug from the name. An existing one sends the id it already has.
        var id = Slug(string.IsNullOrWhiteSpace(req.Id) ? req.Name : req.Id);
        if (id.Length < 2)
        {
            return Result<CountryDto>.Invalid("Give the country a name.");
        }
        if (string.IsNullOrWhiteSpace(req.Name))
        {
            return Result<CountryDto>.Invalid("Give the country a name.");
        }

        var row = await db.Countries.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (row is null)
        {
            row = new Country { Id = id, IsActive = true };
            db.Countries.Add(row);
        }

        var currency = Blank(req.Currency)?.ToUpperInvariant();
        if (currency is not null && !CurrencyRules.IsCode(currency))
        {
            return Result<CountryDto>.Invalid("The currency is a three-letter code, like USD, AED or GBP.");
        }
        if (req.Rate is <= 0)
        {
            return Result<CountryDto>.Invalid("The exchange rate has to be more than 0.");
        }

        var currencyChanged = row.Currency != currency;

        row.Name = req.Name.Trim();
        row.Code = Blank(req.Code)?.ToUpperInvariant();
        row.Currency = currency;
        row.SortOrder = req.SortOrder;

        // Plans are priced there from this rate, so a country with a currency
        // always gets one: the Super Admin's, or today's.
        if (currency is null || currency == CurrencyRules.Base)
        {
            row.RateFromInr = null;
            row.RateUpdatedAt = null;
        }
        else if (req.Rate is { } typed)
        {
            row.RateFromInr = typed;
            row.RateUpdatedAt = DateTimeOffset.UtcNow;
        }
        else if (currencyChanged || row.RateFromInr is null)
        {
            row.RateFromInr = await rates.RateAsync(CurrencyRules.ChargeCurrency(currency), false, ct);
            row.RateUpdatedAt = row.RateFromInr is null ? null : DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(ct);

        var saved = (await CountriesAsync(false, ct)).First(c => c.Id == id);
        return Result<CountryDto>.Success(saved);
    }

    /// <summary>Today's exchange rate for one country, fetched now.</summary>
    public async Task<Result<CountryDto>> RefreshRateAsync(string id, CancellationToken ct)
    {
        var row = await db.Countries.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (row is null)
        {
            return Result<CountryDto>.NotFound("That country no longer exists.");
        }
        if (row.Currency is null || row.Currency == CurrencyRules.Base)
        {
            return Result<CountryDto>.Invalid("This country pays in rupees, so it needs no exchange rate.");
        }

        var rate = await rates.RateAsync(CurrencyRules.ChargeCurrency(row.Currency), true, ct);
        if (rate is null)
        {
            return Result<CountryDto>.Invalid(
                "Today's rate could not be fetched. Type the rate yourself on the country, or try again later.");
        }

        row.RateFromInr = rate;
        row.RateUpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Result<CountryDto>.Success((await CountriesAsync(false, ct)).First(c => c.Id == id));
    }

    public async Task<Result<StateDto>> SaveStateAsync(SaveStateRequest req, CancellationToken ct)
    {
        var id = Slug(string.IsNullOrWhiteSpace(req.Id) ? req.Name : req.Id);
        if (id.Length < 2 || string.IsNullOrWhiteSpace(req.Name))
        {
            return Result<StateDto>.Invalid("Give the state a name.");
        }
        if (!await db.Countries.AnyAsync(c => c.Id == req.CountryId, ct))
        {
            return Result<StateDto>.Invalid("Pick the country it belongs to.");
        }

        var row = await db.States.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (row is null)
        {
            row = new State { Id = id, IsActive = true };
            db.States.Add(row);
        }

        row.CountryId = req.CountryId;
        row.Name = req.Name.Trim();
        row.SortOrder = req.SortOrder;

        await db.SaveChangesAsync(ct);

        var saved = (await StatesAsync(null, false, ct)).First(s => s.Id == id);
        return Result<StateDto>.Success(saved);
    }

    public async Task<Result<CityRowDto>> SaveCityAsync(SaveCityRequest req, CancellationToken ct)
    {
        var id = Slug(string.IsNullOrWhiteSpace(req.Id) ? req.Name : req.Id);
        if (id.Length < 2 || string.IsNullOrWhiteSpace(req.Name))
        {
            return Result<CityRowDto>.Invalid("Give the city a name.");
        }

        var state = await db.States.FirstOrDefaultAsync(s => s.Id == req.StateId, ct);
        if (state is null)
        {
            return Result<CityRowDto>.Invalid("Pick the state it belongs to.");
        }

        var row = await db.Cities.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (row is null)
        {
            row = new City { Id = id, IsActive = true };
            db.Cities.Add(row);
        }

        row.Name = req.Name.Trim();
        row.StateId = state.Id;
        // The state's name is kept on the city as well, because every screen
        // that prints "Hyderabad, Telangana" reads it from here.
        row.State = state.Name;
        row.Landmark = Blank(req.Landmark);
        row.SortOrder = req.SortOrder;

        await db.SaveChangesAsync(ct);

        var saved = (await CityRowsAsync(null, ct)).First(c => c.Id == id);
        return Result<CityRowDto>.Success(saved);
    }

    /* ------------------------- city photos (27 Nov 2026) ------------------------- */

    /// <summary>
    /// Sets a city's photo, or removes it when the address is empty. The photo must be
    /// one CorHub stored itself (/uploads/...), never an outside address.
    /// </summary>
    public async Task<Result<CityRowDto>> SetCityPhotoAsync(string cityId, string? photoUrl, CancellationToken ct)
    {
        var row = await db.Cities.FirstOrDefaultAsync(c => c.Id == cityId, ct);
        if (row is null)
        {
            return Result<CityRowDto>.NotFound("No such city.");
        }

        var url = Blank(photoUrl);
        if (url is not null)
        {
            if (!url.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase) || url.Contains("..") || url.Length > 400)
            {
                return Result<CityRowDto>.Invalid("Upload the photo here first; outside picture addresses are not accepted.");
            }
            if (!await db.MediaFiles.AnyAsync(m => m.Url == url && m.ContentType.StartsWith("image/"), ct))
            {
                return Result<CityRowDto>.Invalid("That photo was not found. Upload it again.");
            }
        }

        row.PhotoUrl = url;
        await db.SaveChangesAsync(ct);
        return Result<CityRowDto>.Success((await CityRowsAsync(null, ct)).First(c => c.Id == cityId));
    }

    /// <summary>
    /// Deletes a city nobody uses: no business covers it and nothing was ever listed or
    /// asked for in it. Otherwise it can only be switched off, so old records keep their city.
    /// </summary>
    public async Task<Result<bool>> DeleteCityAsync(string cityId, CancellationToken ct)
    {
        var row = await db.Cities.FirstOrDefaultAsync(c => c.Id == cityId, ct);
        if (row is null)
        {
            return Result<bool>.NotFound("No such city.");
        }

        var used = await db.BusinessCities.AnyAsync(x => x.CityId == cityId, ct)
                   || await db.BusinessLocalities.AnyAsync(x => x.CityId == cityId, ct)
                   || await db.ServiceListings.AnyAsync(x => x.CityId == cityId, ct)
                   || await db.Properties.AnyAsync(x => x.CityId == cityId, ct)
                   || await db.RoomListings.AnyAsync(x => x.CityId == cityId, ct)
                   || await db.Leads.AnyAsync(x => x.CityId == cityId, ct)
                   || await db.EducationProfiles.AnyAsync(x => x.CityId == cityId, ct);
        if (used)
        {
            return Result<bool>.Invalid(
                $"{row.Name} already has businesses, listings or enquiries, so it cannot be deleted. Switch it off instead: it disappears for users and nothing is lost.");
        }

        db.Cities.Remove(row);
        await db.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }

    public async Task<Result<bool>> SetActiveAsync(
        string level, string id, bool active, CancellationToken ct)
    {
        switch ((level ?? "").Trim().ToLowerInvariant())
        {
            case "country":
            {
                var row = await db.Countries.FirstOrDefaultAsync(c => c.Id == id, ct);
                if (row is null)
                {
                    return Result<bool>.NotFound("No such country.");
                }
                if (!active && !await AnotherCountryRunsAsync(id, ct))
                {
                    return Result<bool>.Invalid(
                        "This is the only country running. Turn another one on first.");
                }
                row.IsActive = active;
                break;
            }

            case "state":
            {
                var row = await db.States.Include(s => s.Country)
                    .FirstOrDefaultAsync(s => s.Id == id, ct);
                if (row is null)
                {
                    return Result<bool>.NotFound("No such state.");
                }
                if (active && row.Country?.IsActive == false)
                {
                    return Result<bool>.Invalid(
                        $"{row.Country.Name} is switched off, so nothing inside it can run. " +
                        "Turn the country on first.");
                }
                row.IsActive = active;
                break;
            }

            case "city":
            {
                var row = await db.Cities.Include(c => c.StateRef)!.ThenInclude(s => s!.Country)
                    .FirstOrDefaultAsync(c => c.Id == id, ct);
                if (row is null)
                {
                    return Result<bool>.NotFound("No such city.");
                }
                if (active && row.StateRef?.IsActive == false)
                {
                    return Result<bool>.Invalid(
                        $"{row.StateRef.Name} is switched off, so nothing inside it can run. " +
                        "Turn the state on first.");
                }
                if (active && row.StateRef?.Country?.IsActive == false)
                {
                    return Result<bool>.Invalid(
                        $"{row.StateRef.Country.Name} is switched off. Turn the country on first.");
                }
                if (!active && !await AnotherCityRunsAsync(id, ct))
                {
                    return Result<bool>.Invalid(
                        "This is the only city still running. Users would have nowhere to browse.");
                }
                row.IsActive = active;
                break;
            }

            default:
                return Result<bool>.Invalid("Level must be country, state or city.");
        }

        await db.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }

    /* -------------------------------- helpers ------------------------------ */

    private Task<bool> AnotherCountryRunsAsync(string exceptId, CancellationToken ct) =>
        db.Countries.AnyAsync(c => c.Id != exceptId && c.IsActive, ct);

    /// <summary>
    /// True when at least one other city is reachable. Leaving the platform
    /// with none would empty every browse screen at once.
    /// </summary>
    private Task<bool> AnotherCityRunsAsync(string exceptId, CancellationToken ct) =>
        db.Cities.AnyAsync(
            c => c.Id != exceptId
                 && c.IsActive
                 && c.StateRef!.IsActive
                 && c.StateRef.Country!.IsActive,
            ct);

    /// <summary>"Tamil Nadu" becomes "tamil-nadu", which is what ids look like.</summary>
    private static string Slug(string raw)
    {
        var cleaned = new string(
            (raw ?? "").Trim().ToLowerInvariant()
            .Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')
            .ToArray());

        while (cleaned.Contains("--"))
        {
            cleaned = cleaned.Replace("--", "-");
        }
        return cleaned.Trim('-');
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
