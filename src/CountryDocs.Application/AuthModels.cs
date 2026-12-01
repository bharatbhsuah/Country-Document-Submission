namespace CountryDocs.Application;

public sealed record LoginRequest(string Email, string Password);
public sealed record LoginUser(Guid Id, string Name, string Email, string Role, IReadOnlyList<string> Countries);
public sealed record LoginResponse(string Token, DateTimeOffset ExpiresAt, LoginUser User);

public interface ITokenService
{
    LoginResponse CreateToken(Guid userId, string name, string email, string role, IReadOnlyList<string> countries);
}
