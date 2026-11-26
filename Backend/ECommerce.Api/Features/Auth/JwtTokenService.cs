using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using ECommerce.Api.Domain;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ECommerce.Api.Features.Auth;

public interface IJwtTokenService
{
// Generates a JWT for the given user and roles. The token is signed with the same key that Program.cs uses to validate tokens.
    string GenerateToken(ApplicationUser user, IEnumerable<string> roles);
}

public static class AppClaimTypes
{
    /// <summary>
    /// Copy of Identity's SecurityStamp at sign-in. Identity changes the stamp when a user's roles,
    /// email or status change, and every request compares the two (see Program.cs), so old tokens stop working.
    /// </summary>
    public const string SecurityStamp = "security_stamp";
}

public sealed class JwtTokenService(IOptions<JwtSettings> settings) : IJwtTokenService
{
    public string GenerateToken(ApplicationUser user, IEnumerable<string> roles)
    {
        // The same full key the token validation in Program.cs uses (see JwtSettings.GetSigningKey).
        var credentials = new SigningCredentials(new SymmetricSecurityKey(settings.Value.GetSigningKey()), SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.DisplayName),
            // Copy of Identity's SecurityStamp at sign-in. Identity changes the stamp when a user's roles, email or status change, and every request compares the two (see Program.cs), so old tokens stop working.
            new(AppClaimTypes.SecurityStamp, user.SecurityStamp ?? string.Empty),
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
// The token expires after the configured number of hours, but the user can still use it until the SecurityStamp changes (e.g. they change their password or an admin disables their account).
        var token = new JwtSecurityToken(
            issuer: settings.Value.Issuer,
            audience: settings.Value.Audience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(settings.Value.ExpiryHours),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
