using EstateHub.Utility.Dtos;

namespace EstateHub.BusinessLayer.Interfaces;

/// <summary>
/// Where the platform operates: country, then state, then city.
///
/// A city only reaches a user when it is switched on *and* the state and
/// country above it are too — that is how a whole region is taken out of
/// service in one move. Nothing is ever deleted, because every listing,
/// business and enquiry ever written carries a city id.
/// </summary>
public interface ILocationService
{
    /* -------------------------------- reading ------------------------------ */

    /// <summary>
    /// The cities a user may choose from: switched on, under a state and
    /// country that are also on. Optionally only those with something on offer.
    /// </summary>
    Task<IReadOnlyList<CityRowDto>> ServiceableCitiesAsync(bool withServicesOnly, CancellationToken ct);

    /// <summary>Every country, with counts. Super Admin only.</summary>
    Task<IReadOnlyList<CountryDto>> CountriesAsync(bool activeOnly, CancellationToken ct);

    /// <summary>Every state, or one country's.</summary>
    Task<IReadOnlyList<StateDto>> StatesAsync(string? countryId, bool activeOnly, CancellationToken ct);

    /// <summary>Every city, or one state's, with what is on offer in each.</summary>
    Task<IReadOnlyList<CityRowDto>> CitiesAsync(string? stateId, bool activeOnly, CancellationToken ct);

    /* -------------------------------- writing ------------------------------ */

    Task<Result<CountryDto>> SaveCountryAsync(SaveCountryRequest req, CancellationToken ct);

    /// <summary>Fetches today's exchange rate for a country now.</summary>
    Task<Result<CountryDto>> RefreshRateAsync(string id, CancellationToken ct);

    Task<Result<StateDto>> SaveStateAsync(SaveStateRequest req, CancellationToken ct);

    Task<Result<CityRowDto>> SaveCityAsync(SaveCityRequest req, CancellationToken ct);
    Task<Result<CityRowDto>> SetCityPhotoAsync(string cityId, string? photoUrl, CancellationToken ct);
    Task<Result<bool>> DeleteCityAsync(string cityId, CancellationToken ct);

    /// <summary>
    /// Switches a country, state or city on or off. Switching a city on while
    /// the state above it is off is refused rather than silently doing nothing.
    /// </summary>
    Task<Result<bool>> SetActiveAsync(string level, string id, bool active, CancellationToken ct);
}
