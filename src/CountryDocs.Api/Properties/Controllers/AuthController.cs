using CountryDocs.Application;
using CountryDocs.Domain;
using CountryDocs.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CountryDocs.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(AppDbContext dbContext, ITokenService tokenService) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("login")]
    [ProducesResponseType(typeof(LoginResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request)
    {
        var user = await dbContext.Users.Include(item => item.UserCountries).SingleOrDefaultAsync(item => item.Email == request.Email);
        if (user is null || new PasswordHasher<User>().VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed) return Unauthorized();
        var countries = user.UserCountries.Select(item => item.CountryCode).Order().ToArray();
        return Ok(tokenService.CreateToken(user.Id, user.Name, user.Email, user.Role.ToString(), countries));
    }
}
