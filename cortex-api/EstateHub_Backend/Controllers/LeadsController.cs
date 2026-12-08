using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Enums;
using EstateHub.Utility.Dtos;
using EstateHub.BusinessLayer.Services;
using EstateHub.BusinessLayer.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.Backend.Controllers;

public class LeadsController(LeadService leads, ISubscriptionService subscriptions) : ApiControllerBase
{
    /// <summary>
    /// Post a requirement. Open to anyone — a visitor who has not signed in
    /// is still a customer, and turning them away costs the businesses work.
    /// </summary>
    [HttpPost]
    [Authorize] // 27 Nov 2026: an enquiry needs a signed-in customer, so the free-trial rule applies.
    public async Task<ActionResult<PostLeadResponse>> Post(PostLeadRequest req, CancellationToken ct)
    {
        if (req.Requirement.Trim().Length < 15)
        {
            return BadRequest(new { error = "Say a little more about the job." });
        }
        if (req.CustomerPhone.Trim().Length < 6)
        {
            return BadRequest(new { error = "A working phone number is required." });
        }

        /*
         * Check the two enums here rather than letting Enum.Parse throw inside
         * the service. A client sending a word this API does not know is a bad
         * request, not a server fault, and the caller deserves to be told
         * which word rather than reading "500" and guessing.
         */
        if (!Enum.TryParse<LeadOrigin>(req.Origin, ignoreCase: true, out _))
        {
            return BadRequest(new { error = $"Unknown origin '{req.Origin}'." });
        }
        if (!Enum.TryParse<LeadUrgency>(req.Urgency?.Replace(" ", ""), ignoreCase: true, out _))
        {
            return BadRequest(new { error = $"Unknown urgency '{req.Urgency}'." });
        }

        // A customer on the free trial can look, not send enquiries. Ask for a plan.
        var blocked = await subscriptions.UserBlockedFromActingAsync(AccountId, ct);
        if (blocked is not null)
        {
            return StatusCode(StatusCodes.Status402PaymentRequired, new { error = blocked, needPlan = true });
        }

        return Ok(await leads.PostAsync(req, AccountId, ct));
    }

    /// <summary>The calling business's inbox.</summary>
    [HttpGet("inbox")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<IEnumerable<LeadDto>>> Inbox(
        [FromQuery] string? status, CancellationToken ct = default)
    {
        if (BusinessId is null)
        {
            return Ok(Array.Empty<LeadDto>());
        }

        var query = leads.InboxFor(BusinessId.Value);
        if (!string.IsNullOrWhiteSpace(status) &&
            Enum.TryParse<LeadStatus>(status, ignoreCase: true, out var parsed))
        {
            query = (IOrderedQueryable<LeadRecipient>)query.Where(r => r.Status == parsed);
        }

        var rows = await query.AsNoTracking().ToListAsync(ct);
        return Ok(rows.Select(r => r.ToDto()));
    }

    /// <summary>
    /// What the enquiries notification shows. Counted server-side so the rail
    /// does not download the whole inbox every minute to render one number.
    /// </summary>
    [HttpGet("unseen-count")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<LeadCountsDto>> UnseenCount(CancellationToken ct)
    {
        if (BusinessId is null)
        {
            return Ok(new LeadCountsDto(0, 0));
        }

        var rows = await leads.InboxFor(BusinessId.Value)
            .Select(r => r.IsSeen)
            .ToListAsync(ct);

        return Ok(new LeadCountsDto(rows.Count(seen => !seen), rows.Count));
    }

    [HttpPost("{id:guid}/seen")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<IActionResult> MarkSeen(Guid id, CancellationToken ct) =>
        BusinessId is not null && await leads.MarkSeenAsync(id, BusinessId.Value, ct)
            ? NoContent()
            : NotFound();

    [HttpPost("set-status")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<IActionResult> SetStatus(SetLeadStatusByIdRequest req, CancellationToken ct)
    {
        var id = req.RecipientId;
        if (!Enum.TryParse<LeadStatus>(req.Status, ignoreCase: true, out var status))
        {
            return BadRequest(new { error = "Unknown status." });
        }
        if (BusinessId is null)
        {
            return Forbid();
        }
        return await leads.SetStatusAsync(id, BusinessId.Value, status, ct)
            ? NoContent()
            : NotFound();
    }

    [HttpPost("{id:guid}/notes")]
    [Authorize(Roles = "owner,superadmin")]
    public async Task<ActionResult<LeadNoteDto>> AddNote(
        Guid id, AddLeadNoteRequest req, CancellationToken ct)
    {
        if (BusinessId is null || AccountId is null)
        {
            return Forbid();
        }

        var note = await leads.AddNoteAsync(id, BusinessId.Value, AccountId.Value, req.Body, ct);
        return note is null ? NotFound() : Ok(note);
    }
}
