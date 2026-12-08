using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using EstateHub.DataAccess.Entities;
using EstateHub.Utility.Enums;
using Microsoft.IdentityModel.Tokens;

namespace EstateHub.BusinessLayer.Services;

public class JwtOptions
{
    public string Issuer { get; set; } = "estatehub";
    public string Audience { get; set; } = "estatehub-web";
    public string Key { get; set; } = "";
    public int LifetimeMinutes { get; set; } = 480;
}

public class TokenService(JwtOptions options)
{
    /// <summary>The business the caller owns, so controllers need not re-query.</summary>
    public const string BusinessClaim = "business_id";

    public (string Token, DateTimeOffset ExpiresAt) Issue(Account account, Guid? businessId)
    {
        var expires = DateTimeOffset.UtcNow.AddMinutes(options.LifetimeMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, account.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, account.Email),
            new(ClaimTypes.Name, account.FullName),
            // Lower-cased so it matches the role strings the Angular app uses.
            new(ClaimTypes.Role, account.Role.ToString().ToLowerInvariant()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (businessId is not null)
        {
            claims.Add(new Claim(BusinessClaim, businessId.Value.ToString()));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Key));
        var token = new JwtSecurityToken(
            issuer: options.Issuer,
            audience: options.Audience,
            claims: claims,
            expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}
