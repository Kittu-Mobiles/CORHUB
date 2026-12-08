using EstateHub.BusinessLayer.Interfaces;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Where the platform operates: country, then state, then city.
///
/// Reading the serviceable cities is public — every user needs it to pick a
/// city. Everything else belongs to the Super Admin.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/locations")]
public class LocationsController(ILocationService locations) : ApiControllerBase
{
    /* --------------------------------- public ------------------------------ */

    /// <summary>
    /// The cities a user may choose from: switched on, inside a state and
    /// country that are also on. `?withServices=true` narrows it to the ones
    /// that actually have something listed.
    /// </summary>
    [HttpGet("cities")]
    [AllowAnonymous]
    public async Task<ActionResult<IEnumerable<CityRowDto>>> Cities(
        [FromQuery] bool withServices = false, CancellationToken ct = default) =>
        Ok(await locations.ServiceableCitiesAsync(withServices, ct));

    /* ------------------------------ super admin ---------------------------- */

    [HttpGet("countries")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<IEnumerable<CountryDto>>> Countries(
        [FromQuery] bool activeOnly = false, CancellationToken ct = default) =>
        Ok(await locations.CountriesAsync(activeOnly, ct));

    [HttpGet("states")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<IEnumerable<StateDto>>> States(
        [FromQuery] string? country,
        [FromQuery] bool activeOnly = false,
        CancellationToken ct = default) =>
        Ok(await locations.StatesAsync(country, activeOnly, ct));

    /// <summary>Every city, with what is actually on offer in each.</summary>
    [HttpGet("all-cities")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<IEnumerable<CityRowDto>>> AllCities(
        [FromQuery] string? state,
        [FromQuery] bool activeOnly = false,
        CancellationToken ct = default) =>
        Ok(await locations.CitiesAsync(state, activeOnly, ct));

    [HttpPost("countries/save")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<CountryDto>> SaveCountry(
        SaveCountryRequest req, CancellationToken ct)
    {
        var result = await locations.SaveCountryAsync(req, ct);
        return result.Ok ? Ok(result.Value) : Fail(result.Code, result.Error);
    }

    /// <summary>Fetches today's exchange rate for a country; its plan prices follow.</summary>
    [HttpPost("countries/rate")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<CountryDto>> RefreshRate(CountryRateRequest req, CancellationToken ct)
    {
        var result = await locations.RefreshRateAsync(req.Id, ct);
        return result.Ok ? Ok(result.Value) : Fail(result.Code, result.Error);
    }

    [HttpPost("states/save")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<StateDto>> SaveState(SaveStateRequest req, CancellationToken ct)
    {
        var result = await locations.SaveStateAsync(req, ct);
        return result.Ok ? Ok(result.Value) : Fail(result.Code, result.Error);
    }

    [HttpPost("cities/save")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<CityRowDto>> SaveCity(SaveCityRequest req, CancellationToken ct)
    {
        var result = await locations.SaveCityAsync(req, ct);
        return result.Ok ? Ok(result.Value) : Fail(result.Code, result.Error);
    }

    /// <summary>
    /// Switches a country, state or city on or off. Nothing is deleted —
    /// every listing ever written carries a city id.
    /// </summary>
    /// <summary>Sets or removes a city's photo (27 Nov 2026). Upload it through /api/media/upload first.</summary>
    [HttpPost("cities/photo")]
    [Authorize(Roles = "superadmin")]
    public async Task<ActionResult<CityRowDto>> SetCityPhoto(SetCityPhotoRequest req, CancellationToken ct)
    {
        var result = await locations.SetCityPhotoAsync(req.CityId, req.PhotoUrl, ct);
        return result.Ok ? Ok(result.Value) : Fail(result.Code, result.Error);
    }

    /// <summary>Deletes a city that nothing uses yet; a city in use can only be switched off.</summary>
    [HttpPost("cities/delete")]
    [Authorize(Roles = "superadmin")]
    public async Task<IActionResult> DeleteCity(DeleteCityRequest req, CancellationToken ct)
    {
        var result = await locations.DeleteCityAsync(req.CityId, ct);
        return result.Ok ? NoContent() : Fail(result.Code, result.Error);
    }

    [HttpPost("set-active")]
    [Authorize(Roles = "superadmin")]
    public async Task<IActionResult> SetActive(SetLocationActiveRequest req, CancellationToken ct)
    {
        var result = await locations.SetActiveAsync(req.Level, req.Id, req.Active, ct);
        return result.Ok ? NoContent() : Fail(result.Code, result.Error);
    }

    /* ------------------------------- plumbing ------------------------------ */

    private ActionResult Fail(ResultCode code, string? error) => code switch
    {
        ResultCode.NotFound => NotFound(new { error }),
        ResultCode.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error }),
        _ => BadRequest(new { error })
    };
}
