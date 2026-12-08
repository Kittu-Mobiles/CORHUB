using EstateHub.BusinessLayer.Services;
using EstateHub.DataAccess.Context;
using EstateHub.Utility.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EstateHub.Backend.Controllers;

/// <summary>
/// The Super Admin's keys for Razorpay, SMTP email, Twilio SMS and calling.
/// Super Admin only. Secrets go in and are never sent back out.
///
/// Reads are GET, writes are POST. The deployment target rejects PUT, DELETE
/// and PATCH, so this API never uses them.
/// </summary>
[Route("api/admin/integrations")]
[Authorize(Roles = "superadmin")]
public class IntegrationsController(IntegrationSettingsService settings, EstateHubContext db) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<IntegrationDto>>> List(CancellationToken ct)
    {
        // Fresh from the database, so a save made through another copy of the API shows at once.
        await settings.ReloadAsync(ct);
        return Ok(settings.List());
    }

    [HttpPost("save")]
    public async Task<ActionResult<IntegrationDto>> Save(SaveIntegrationRequest req, CancellationToken ct)
    {
        if (AccountId is not { } id)
        {
            return Unauthorized();
        }

        var result = await settings.SaveAsync(req, id, ct);
        return result.Ok
            ? Ok(result.Value)
            : result.Code == ResultCode.NotFound
                ? NotFound(new { error = result.Error })
                : BadRequest(new { error = result.Error });
    }

    [HttpPost("test")]
    public async Task<ActionResult<IntegrationTestDto>> Test(TestIntegrationRequest req, CancellationToken ct)
    {
        var email = AccountId is { } id
            ? await db.Accounts.AsNoTracking().Where(a => a.Id == id).Select(a => a.Email).FirstOrDefaultAsync(ct)
            : null;

        return Ok(await settings.TestAsync(req, email, ct));
    }
}
