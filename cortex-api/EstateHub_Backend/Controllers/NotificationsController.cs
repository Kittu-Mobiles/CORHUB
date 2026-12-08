using EstateHub.DataAccess.Context;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// The bell: every notification the signed-in person was sent — the same ones
/// that pop up in the browser and in the CorHub mobile app. Used by both.
///
/// Reads are GET, writes are POST. The deployment target rejects PUT, DELETE
/// and PATCH, so this API never uses them.
/// </summary>
[Route("api/notifications")]
[Authorize]
public class NotificationsController(EstateHubContext db) : ApiControllerBase
{
    /// <summary>Newest first. ?take= up to 100 (default 50).</summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<AppNotificationDto>>> List([FromQuery] int take = 50, CancellationToken ct = default)
    {
        if (AccountId is not { } id)
        {
            return Unauthorized();
        }
        var rows = await db.AppNotifications.AsNoTracking()
            .Where(n => n.AccountId == id)
            .OrderByDescending(n => n.CreatedAt)
            .Take(Math.Clamp(take, 1, 100))
            .Select(n => new AppNotificationDto(n.Id, n.Title, n.Body, n.Url, n.CreatedAt, n.ReadAt != null))
            .ToListAsync(ct);
        return Ok(rows);
    }

    /// <summary>The number on the bell (and on the app icon).</summary>
    [HttpGet("unread-count")]
    public async Task<ActionResult<object>> UnreadCount(CancellationToken ct)
    {
        if (AccountId is not { } id)
        {
            return Unauthorized();
        }
        var count = await db.AppNotifications.CountAsync(n => n.AccountId == id && n.ReadAt == null, ct);
        return Ok(new { count });
    }

    /// <summary>Marks one read — or all, with no id.</summary>
    [HttpPost("read")]
    public async Task<ActionResult<object>> Read(MarkNotificationReadRequest req, CancellationToken ct)
    {
        if (AccountId is not { } id)
        {
            return Unauthorized();
        }
        var now = DateTimeOffset.UtcNow;
        var marked = await db.AppNotifications
            .Where(n => n.AccountId == id && n.ReadAt == null && (req.Id == null || n.Id == req.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, (DateTimeOffset?)now), ct);
        return Ok(new { marked });
    }
}
