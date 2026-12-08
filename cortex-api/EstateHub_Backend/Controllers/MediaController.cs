using EstateHub.BusinessLayer.Interfaces;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// Photographs and documents.
///
/// A file is uploaded once, here, and stored on disk; everything else — a
/// listing, a property, a business profile — then refers to it by the URL this
/// returns. That keeps images out of the database and lets the browser fetch
/// them straight from a URL, cached, instead of hauling base64 through JSON.
/// </summary>
[Authorize(Roles = "owner,superadmin")]
[Route("api/media")]
public class MediaController(IMediaService media) : ApiControllerBase
{
    /// <summary>
    /// Uploads one file. `kind` is "listing", "property", "business" or
    /// "document". Send it as multipart/form-data with the file in `file`.
    /// </summary>
    [HttpPost("upload")]
    [RequestSizeLimit(8 * 1024 * 1024)]
    public async Task<ActionResult<MediaDto>> Upload(
        IFormFile file, [FromForm] string kind = "listing", CancellationToken ct = default)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "Choose a file to upload." });
        }

        await using var stream = file.OpenReadStream();
        var upload = new UploadedFile(file.FileName, file.ContentType, file.Length, stream);

        var result = await media.SaveAsync(upload, kind, BusinessId, AccountId, ct);
        return result.Ok ? Ok(result.Value) : BadRequest(new { error = result.Error });
    }

    /// <summary>
    /// Several files at once, which is what picking photographs for a listing
    /// actually looks like. Whatever succeeds comes back; the rest are named.
    /// </summary>
    [HttpPost("upload-many")]
    [RequestSizeLimit(40 * 1024 * 1024)]
    public async Task<ActionResult<UploadManyResponse>> UploadMany(
        List<IFormFile> files, [FromForm] string kind = "listing", CancellationToken ct = default)
    {
        if (files is null || files.Count == 0)
        {
            return BadRequest(new { error = "Choose at least one file." });
        }

        var saved = new List<MediaDto>();
        var refused = new List<UploadRefusal>();

        foreach (var file in files)
        {
            await using var stream = file.OpenReadStream();
            var upload = new UploadedFile(file.FileName, file.ContentType, file.Length, stream);
            var result = await media.SaveAsync(upload, kind, BusinessId, AccountId, ct);

            if (result.Ok && result.Value is not null)
            {
                saved.Add(result.Value);
            }
            else
            {
                refused.Add(new UploadRefusal(file.FileName, result.Error ?? "That file could not be stored."));
            }
        }

        return Ok(new UploadManyResponse(saved, refused));
    }

    /// <summary>Everything the calling business has uploaded.</summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<MediaDto>>> Mine(
        [FromQuery] string? kind, CancellationToken ct) =>
        BusinessId is null
            ? Ok(Array.Empty<MediaDto>())
            : Ok(await media.ForBusinessAsync(BusinessId.Value, kind, ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<MediaDto>> Get(Guid id, CancellationToken ct)
    {
        var row = await media.GetAsync(id, ct);
        return row is null ? NotFound() : Ok(row);
    }

    /// <summary>Removes the row and the file on disk.</summary>
    [HttpPost("remove")]
    public async Task<IActionResult> Remove(RemoveMediaRequest req, CancellationToken ct)
    {
        var result = await media.RemoveAsync(req.MediaId, BusinessId, IsSuperAdmin, ct);

        if (result.Ok)
        {
            return NoContent();
        }
        return result.Code switch
        {
            ResultCode.NotFound => NotFound(new { error = result.Error }),
            ResultCode.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.Error }),
            _ => BadRequest(new { error = result.Error })
        };
    }
}

public record UploadRefusal(string FileName, string Reason);

public record UploadManyResponse(IReadOnlyList<MediaDto> Saved, IReadOnlyList<UploadRefusal> Refused);
