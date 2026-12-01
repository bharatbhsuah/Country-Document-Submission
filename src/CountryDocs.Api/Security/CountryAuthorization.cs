using CountryDocs.Application;
using CountryDocs.Domain;
using CountryDocs.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace CountryDocs.Api.Security;

public sealed record CountryResource(string CountryCode);

public sealed class CountryAccessRequirement : IAuthorizationRequirement;

public sealed class AssignedReviewerRequirement : IAuthorizationRequirement;

public sealed class CountryAccessHandler(AppDbContext dbContext, ICurrentUser currentUser) : AuthorizationHandler<CountryAccessRequirement, CountryResource>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, CountryAccessRequirement requirement, CountryResource resource)
    {
        if (currentUser.Id is not { } userId) return;
        if (await dbContext.UserCountries.AnyAsync(item => item.UserId == userId && item.CountryCode == resource.CountryCode)) context.Succeed(requirement);
    }
}

public sealed class AssignedReviewerHandler(AppDbContext dbContext, ICurrentUser currentUser) : AuthorizationHandler<AssignedReviewerRequirement, Submission>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AssignedReviewerRequirement requirement, Submission submission)
    {
        if (currentUser.Id is not { } userId) return;
        var isAssigned = await dbContext.DecisionAttempts.AnyAsync(item => item.SubmissionId == submission.Id && item.ReviewerId == userId && item.Outcome == AttemptOutcome.Pending);
        var hasCountryAccess = await dbContext.UserCountries.AnyAsync(item => item.UserId == userId && item.CountryCode == submission.CountryCode);
        if (isAssigned && hasCountryAccess) context.Succeed(requirement);
    }
}
