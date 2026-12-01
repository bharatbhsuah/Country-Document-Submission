using CountryDocs.Api.Security;
using CountryDocs.Application;
using CountryDocs.Domain;
using CountryDocs.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CountryDocs.Api.Controllers;

[ApiController]
[Route("api/v1/countries")]
[Authorize(Policy = "EditorOnly")]
public sealed class CountriesController(AppDbContext dbContext, IAuthorizationService authorizationService) : ControllerBase
{
    [HttpGet("{code}/reviewers")]
    public async Task<ActionResult<IReadOnlyList<UserSummary>>> Reviewers(string code, CancellationToken cancellationToken)
    {
        if (!(await authorizationService.AuthorizeAsync(User, new CountryResource(code), new CountryAccessRequirement())).Succeeded) return NotFound();
        var users = await dbContext.Users.AsNoTracking().Where(user => user.Role == UserRole.Reviewer && user.UserCountries.Any(country => country.CountryCode == code)).OrderBy(user => user.Name).Select(user => new UserSummary(user.Id, user.Name, user.Email)).ToListAsync(cancellationToken);
        return Ok(users);
    }

    [HttpGet("{code}/recipients")]
    public async Task<ActionResult<IReadOnlyList<RecipientResponse>>> Recipients(string code, CancellationToken cancellationToken)
    {
        if (!(await authorizationService.AuthorizeAsync(User, new CountryResource(code), new CountryAccessRequirement())).Succeeded) return NotFound();
        var recipients = await dbContext.Recipients.AsNoTracking().Where(item => item.CountryCode == code).OrderBy(item => item.Name).Select(item => new RecipientResponse(item.Id, item.Name, item.CountryCode)).ToListAsync(cancellationToken);
        return Ok(recipients);
    }
}
