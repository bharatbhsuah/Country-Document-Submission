using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using CountryDocs.Application;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CountryDocs.Infrastructure;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public required string SigningKey { get; init; }
    public string Issuer { get; init; } = "CountryDocs";
    public string Audience { get; init; } = "CountryDocs";
}

public sealed class JwtTokenService(IOptions<JwtOptions> options, TimeProvider timeProvider) : ITokenService
{
    public LoginResponse CreateToken(Guid userId, string name, string email, string role, IReadOnlyList<string> countries)
    {
        var configuration = options.Value;
        var expiresAt = timeProvider.GetUtcNow().AddHours(1);
        var claims = new List<Claim> { new(JwtRegisteredClaimNames.Sub, userId.ToString()), new(ClaimTypes.Role, role), new(ClaimTypes.Name, name), new(ClaimTypes.Email, email) };
        claims.AddRange(countries.Select(country => new Claim("country", country)));
        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration.SigningKey)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(configuration.Issuer, configuration.Audience, claims, expires: expiresAt.UtcDateTime, signingCredentials: credentials);
        return new LoginResponse(new JwtSecurityTokenHandler().WriteToken(token), expiresAt, new LoginUser(userId, name, email, role, countries));
    }
}
