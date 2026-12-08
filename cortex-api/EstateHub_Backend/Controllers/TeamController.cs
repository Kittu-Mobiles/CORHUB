using EstateHub.BusinessLayer.Interfaces;
using EstateHub.DataAccess.Context;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// An owner's saved team: the people who go out on the business's jobs. Added
/// once here, then picked for a booked visit instead of being typed each time.
///
/// Reads are GET, writes are POST with the target in the body. The deployment
/// target rejects PUT, DELETE and PATCH, so this API never uses them.
/// </summary>
[Route("api/team")]
[Authorize(Roles = "owner,superadmin")]
public class TeamController(EstateHubContext db, IBusinessResolver businesses) : ApiControllerBase
{
    /// <summary>How many people one business can keep on its list.</summary>
    private const int MaxMembers = 100;

    /// <summary>Everybody on the team, the ones still working first.</summary>
    [HttpGet]
    public async Task<ActionResult<IEnumerable<TeamMemberDto>>> List(CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);
        if (businessId is null)
        {
            return Ok(Array.Empty<TeamMemberDto>());
        }

        var rows = await db.TeamMembers.AsNoTracking()
            .Where(t => t.BusinessId == businessId)
            .OrderByDescending(t => t.IsActive)
            .ThenBy(t => t.Name)
            .ToListAsync(ct);

        return Ok(rows.Select(ToDto));
    }

    /// <summary>Adds somebody, or changes them when the body carries their id.</summary>
    [HttpPost("save")]
    public async Task<ActionResult<TeamMemberDto>> Save(SaveTeamMemberRequest req, CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);
        if (businessId is null)
        {
            return BadRequest(new { error = "Fill in your business profile first." });
        }

        var name = (req.Name ?? "").Trim();
        var phone = (req.Phone ?? "").Trim();
        var role = (req.Role ?? "").Trim();

        if (name.Length < 2)
        {
            return BadRequest(new { error = "Enter the person's name." });
        }
        // Their link goes to this number, and it is what the customer rings.
        if (phone.Count(char.IsDigit) < 6)
        {
            return BadRequest(new { error = "Enter a phone number for them — their tracking link is sent to it." });
        }

        TeamMember? row;
        if (req.Id is null)
        {
            if (await db.TeamMembers.CountAsync(t => t.BusinessId == businessId, ct) >= MaxMembers)
            {
                return BadRequest(new { error = $"A team can have up to {MaxMembers} people. Remove somebody first." });
            }

            row = new TeamMember { BusinessId = businessId.Value };
            db.TeamMembers.Add(row);
        }
        else
        {
            row = await db.TeamMembers.FirstOrDefaultAsync(
                t => t.Id == req.Id && t.BusinessId == businessId, ct);
            if (row is null)
            {
                return NotFound(new { error = "That person is no longer on your team." });
            }
        }

        row.Name = name.Length <= 120 ? name : name[..120];
        row.Phone = phone.Length <= 24 ? phone : phone[..24];
        row.Role = role.Length == 0 ? null : role.Length <= 80 ? role : role[..80];
        row.IsActive = req.Active;

        await db.SaveChangesAsync(ct);
        return Ok(ToDto(row));
    }

    /// <summary>
    /// Takes somebody off the list. A visit they are already on keeps them —
    /// their name and their link — until it is over.
    /// </summary>
    [HttpPost("remove")]
    public async Task<IActionResult> Remove(TeamMemberIdRequest req, CancellationToken ct)
    {
        var businessId = await CallerAsync(ct);

        var row = await db.TeamMembers.FirstOrDefaultAsync(
            t => t.Id == req.Id && t.BusinessId == businessId, ct);
        if (row is null)
        {
            return NotFound(new { error = "That person is no longer on your team." });
        }

        db.TeamMembers.Remove(row);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private Task<Guid?> CallerAsync(CancellationToken ct) =>
        businesses.ForCallerAsync(BusinessId, AccountId, IsSuperAdmin, ct);

    private static TeamMemberDto ToDto(TeamMember t) => new(t.Id, t.Name, t.Phone, t.Role, t.IsActive);
}
