using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CountryDocs.Application;
using CountryDocs.Domain;

namespace CountryDocs.Api.Security;

public sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal Principal => httpContextAccessor.HttpContext?.User ?? new ClaimsPrincipal();

    public Guid? Id => Guid.TryParse(Principal.FindFirstValue(JwtRegisteredClaimNames.Sub) ?? Principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public UserRole? Role => Enum.TryParse<UserRole>(Principal.FindFirstValue(ClaimTypes.Role), true, out var role) ? role : null;

    public IReadOnlySet<string> Countries => Principal.FindAll("country").Select(claim => claim.Value).ToHashSet(StringComparer.Ordinal);
}
