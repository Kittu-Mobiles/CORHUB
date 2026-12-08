using System.Security.Claims;
using EstateHub.BusinessLayer.Services;
using Microsoft.AspNetCore.Mvc;

namespace EstateHub.Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public abstract class ApiControllerBase : ControllerBase
{
    protected Guid? AccountId =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier)
                      ?? User.FindFirstValue("sub"), out var id)
            ? id
            : null;

    protected string? Role => User.FindFirstValue(ClaimTypes.Role);

    protected bool IsSuperAdmin => Role == "superadmin";

    /// <summary>The business the caller owns, taken straight off the token.</summary>
    protected Guid? BusinessId =>
        Guid.TryParse(User.FindFirstValue(TokenService.BusinessClaim), out var id) ? id : null;
}
