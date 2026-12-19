using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Claim = System.Security.Claims.Claim;
using System.Text;
using FindBack.Application.Auth;
using FindBack.Application.Common;
using FindBack.Domain;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace FindBack.Infrastructure.Auth;

public static class FindBackClaims
{
    /// <summary>Identity security stamp; tokens are rejected once the stamp changes (logout-all, deactivation, password reset).</summary>
    public const string SecurityStamp = "fb_sst";
}

/// <summary>Issues HMAC-SHA256 signed JWT access tokens with short lifetimes (RFC 7519).</summary>
public sealed class JwtAccessTokenFactory(IOptions<JwtOptions> options, TimeProvider clock) : IAccessTokenFactory
{
    public AccessToken Create(ApplicationUser user, IReadOnlyList<string> roles)
    {
        var o = options.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(o.AccessTokenMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new(FindBackClaims.SecurityStamp, user.SecurityStamp ?? string.Empty)
        };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.SigningKey));
        var token = new JwtSecurityToken(o.Issuer, o.Audience, claims, now, expires, new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new AccessToken(new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}
