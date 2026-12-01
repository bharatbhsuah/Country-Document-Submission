using System.Security.Cryptography;
using CountryDocs.Api.Security;
using CountryDocs.Api.Validation;
using CountryDocs.Application;
using CountryDocs.Domain;
using CountryDocs.Infrastructure;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CountryDocs.Api.Controllers;

[ApiController]
[Route("api/v1/submissions")]
[Authorize(Policy = "Authenticated")]
public sealed class SubmissionsController(
    AppDbContext dbContext,
    ICurrentUser currentUser,
    IAuthorizationService authorizationService,
    IValidator<CreateSubmissionRequest> createValidator,
    IValidator<SubmissionListQuery> listValidator,
    IValidator<UploadDraftDocumentRequest> uploadValidator,
    IValidator<SubmitRequest> submitValidator,
    IValidator<ApproveRequest> approveValidator,
    IValidator<ReturnRequest> returnValidator,
    IValidator<DistributeRequest> distributeValidator,
    ILogger<SubmissionsController> logger,
    TimeProvider timeProvider) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = "EditorOnly")]
    [ProducesResponseType(typeof(SubmissionResponse), StatusCodes.Status201Created)]
    public async Task<ActionResult<SubmissionResponse>> Create(CreateSubmissionRequest request, CancellationToken cancellationToken)
    {
        var validation = await createValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid) return ValidationProblem(ValidationDetails(ToErrors(validation)));
        if (currentUser.Id is not { } userId) return Forbid();
        if (!await dbContext.Countries.AnyAsync(item => item.Code == request.CountryCode, cancellationToken)) return ValidationProblem(ValidationDetails(new Dictionary<string, string[]> { [nameof(request.CountryCode)] = ["Country does not exist."] }));
        if (!await HasCountryAccess(request.CountryCode)) return Forbid();

        var now = timeProvider.GetUtcNow();
        var submission = new Submission { Id = Guid.NewGuid(), CountryCode = request.CountryCode, Title = request.Title, CreatedById = userId, CreatedAt = now, UpdatedAt = now, Version = 1 };
        dbContext.Submissions.Add(submission);
        AddAudit(submission, "Created", userId, UserRole.Editor, null, SubmissionStatus.Draft, now);
        await SaveAndLog(submission, "Created", userId, UserRole.Editor, null, SubmissionStatus.Draft, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = submission.Id }, ToResponse(submission));
    }

    [HttpGet]
    public async Task<ActionResult<PagedResponse<SubmissionResponse>>> List([FromQuery] SubmissionListQuery query, CancellationToken cancellationToken)
    {
        var validation = await listValidator.ValidateAsync(query, cancellationToken);
        if (!validation.IsValid) return ValidationProblem(ValidationDetails(ToErrors(validation)));
        if (currentUser.Id is not { } userId) return Forbid();

        var submissions = dbContext.Submissions.AsNoTracking().Where(item => dbContext.UserCountries.Any(country => country.UserId == userId && country.CountryCode == item.CountryCode));
        if (query.Status is { } status) submissions = submissions.Where(item => item.Status == status);
        if (query.CountryCode is { } countryCode) submissions = submissions.Where(item => item.CountryCode == countryCode);
        var totalCount = await submissions.CountAsync(cancellationToken);
        var items = await submissions.OrderBy(item => item.Id).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).Select(item => new SubmissionResponse(item.Id, item.CountryCode, item.Title, item.Status, item.CreatedById, item.CreatedAt, item.UpdatedAt, item.Version, item.ApprovedAttemptId, item.DistributionRecipientId, item.DistributedAt, item.DistributedById, null)).ToListAsync(cancellationToken);
        return Ok(new PagedResponse<SubmissionResponse>(items, query.Page, query.PageSize, totalCount));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SubmissionResponse>> GetById(Guid id, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId) return Forbid();
        var submission = await dbContext.Submissions.AsNoTracking().Include(item => item.Attempts).SingleOrDefaultAsync(item => item.Id == id && dbContext.UserCountries.Any(country => country.UserId == userId && country.CountryCode == item.CountryCode), cancellationToken);
        return submission is null ? NotFound() : Ok(ToResponse(submission));
    }

    [HttpPut("{id:guid}/draft-document")]
    [Authorize(Policy = "EditorOnly")]
    public async Task<ActionResult<SubmissionResponse>> UploadDraft(Guid id, [FromForm] UploadDraftDocumentRequest request, CancellationToken cancellationToken)
    {
        var validation = await uploadValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid) return ValidationProblem(ValidationDetails(ToErrors(validation)));
        if (currentUser.Id is not { } userId) return Forbid();
        var submission = await FindForAction(id, cancellationToken);
        if (submission is null) return NotFound();
        if (!await HasCountryAccess(submission.CountryCode)) return Forbid();

        await using var input = request.File!.OpenReadStream();
        using var output = new MemoryStream();
        await input.CopyToAsync(output, cancellationToken);
        var content = output.ToArray();
        if (!HasExpectedMagicBytes(request.File.FileName, content)) return ValidationProblem(ValidationDetails(new Dictionary<string, string[]> { ["file"] = ["The file content does not match its extension."] }));

        var now = timeProvider.GetUtcNow();
        var fromStatus = submission.Status;
        submission.ReplaceDraft(request.File.FileName, request.File.ContentType, content, Convert.ToHexString(SHA256.HashData(content)), userId, now);
        AddAudit(submission, "DraftUploaded", userId, UserRole.Editor, fromStatus, submission.Status, now);
        await SaveAndLog(submission, "DraftUploaded", userId, UserRole.Editor, fromStatus, submission.Status, cancellationToken);
        return Ok(ToResponse(submission));
    }

    [HttpPost("{id:guid}/submit")]
    [Authorize(Policy = "EditorOnly")]
    public async Task<ActionResult<SubmissionResponse>> Submit(Guid id, SubmitRequest request, CancellationToken cancellationToken)
    {
        var validation = await submitValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid) return ValidationProblem(ValidationDetails(ToErrors(validation)));
        if (currentUser.Id is not { } userId) return Forbid();
        var submission = await FindForAction(id, cancellationToken);
        if (submission is null) return NotFound();
        if (!await HasCountryAccess(submission.CountryCode)) return Forbid();
        var reviewerIsEligible = await dbContext.Users.AnyAsync(item => item.Id == request.ReviewerId && item.Role == UserRole.Reviewer && item.UserCountries.Any(country => country.CountryCode == submission.CountryCode), cancellationToken);
        if (!reviewerIsEligible) return ValidationProblem(ValidationDetails(new Dictionary<string, string[]> { [nameof(request.ReviewerId)] = ["Reviewer must be assigned to the submission country."] }));

        var fromStatus = submission.Status;
        var now = timeProvider.GetUtcNow();
        var attempt = submission.Submit(request.ReviewerId, userId, Guid.NewGuid(), Guid.NewGuid(), now);
        dbContext.DocumentSnapshots.Add(attempt.Snapshot);
        dbContext.DecisionAttempts.Add(attempt);
        AddAudit(submission, fromStatus == SubmissionStatus.Returned ? "Resubmitted" : "Submitted", userId, UserRole.Editor, fromStatus, submission.Status, now);
        await SaveAndLog(submission, fromStatus == SubmissionStatus.Returned ? "Resubmitted" : "Submitted", userId, UserRole.Editor, fromStatus, submission.Status, cancellationToken);
        return Ok(ToResponse(submission));
    }

    [HttpPost("{id:guid}/approve")]
    [Authorize(Policy = "ReviewerOnly")]
    public async Task<ActionResult<SubmissionResponse>> Approve(Guid id, ApproveRequest request, CancellationToken cancellationToken)
    {
        var validation = await approveValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid) return ValidationProblem(ValidationDetails(ToErrors(validation)));
        if (currentUser.Id is not { } userId) return Forbid();
        var submission = await FindForAction(id, cancellationToken);
        if (submission is null) return NotFound();
        if (!(await authorizationService.AuthorizeAsync(User, submission, new AssignedReviewerRequirement())).Succeeded) return Forbid();

        var fromStatus = submission.Status;
        var now = timeProvider.GetUtcNow();
        submission.Approve(PendingAttemptId(submission), request.Comment, now);
        AddAudit(submission, "Approved", userId, UserRole.Reviewer, fromStatus, submission.Status, now);
        await SaveAndLog(submission, "Approved", userId, UserRole.Reviewer, fromStatus, submission.Status, cancellationToken);
        return Ok(ToResponse(submission));
    }

    [HttpPost("{id:guid}/return")]
    [Authorize(Policy = "ReviewerOnly")]
    public async Task<ActionResult<SubmissionResponse>> Return(Guid id, ReturnRequest request, CancellationToken cancellationToken)
    {
        var validation = await returnValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid) return ValidationProblem(ValidationDetails(ToErrors(validation)));
        if (currentUser.Id is not { } userId) return Forbid();
        var submission = await FindForAction(id, cancellationToken);
        if (submission is null) return NotFound();
        if (!(await authorizationService.AuthorizeAsync(User, submission, new AssignedReviewerRequirement())).Succeeded) return Forbid();

        var fromStatus = submission.Status;
        var now = timeProvider.GetUtcNow();
        submission.Return(PendingAttemptId(submission), request.Comment, now);
        AddAudit(submission, "Returned", userId, UserRole.Reviewer, fromStatus, submission.Status, now);
        await SaveAndLog(submission, "Returned", userId, UserRole.Reviewer, fromStatus, submission.Status, cancellationToken);
        return Ok(ToResponse(submission));
    }

    [HttpPost("{id:guid}/distribute")]
    [Authorize(Policy = "EditorOnly")]
    public async Task<ActionResult<SubmissionResponse>> Distribute(Guid id, DistributeRequest request, CancellationToken cancellationToken)
    {
        var validation = await distributeValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid) return ValidationProblem(ValidationDetails(ToErrors(validation)));
        if (currentUser.Id is not { } userId) return Forbid();
        var submission = await FindForAction(id, cancellationToken);
        if (submission is null) return NotFound();
        if (!await HasCountryAccess(submission.CountryCode)) return Forbid();
        var recipientIsEligible = await dbContext.Recipients.AnyAsync(item => item.Id == request.RecipientId && item.CountryCode == submission.CountryCode, cancellationToken);
        if (!recipientIsEligible) return ValidationProblem(ValidationDetails(new Dictionary<string, string[]> { [nameof(request.RecipientId)] = ["Recipient must belong to the submission country."] }));

        var fromStatus = submission.Status;
        var now = timeProvider.GetUtcNow();
        submission.Distribute(request.RecipientId, userId, now);
        AddAudit(submission, "Distributed", userId, UserRole.Editor, fromStatus, submission.Status, now);
        await SaveAndLog(submission, "Distributed", userId, UserRole.Editor, fromStatus, submission.Status, cancellationToken);
        return Ok(ToResponse(submission));
    }

    [HttpGet("{id:guid}/attempts")]
    public async Task<ActionResult<IReadOnlyList<DecisionAttemptResponse>>> Attempts(Guid id, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId) return Forbid();
        if (!await CanRead(id, userId, cancellationToken)) return NotFound();
        var attempts = await dbContext.DecisionAttempts.AsNoTracking().Where(item => item.SubmissionId == id && dbContext.UserCountries.Any(country => country.UserId == userId && country.CountryCode == item.Submission.CountryCode)).OrderBy(item => item.AttemptNo).Select(item => new DecisionAttemptResponse(item.Id, item.AttemptNo, item.ReviewerId, item.SubmittedById, item.SubmittedAt, item.Outcome, item.DecidedAt, item.Comment, new SnapshotMetadataResponse(item.Snapshot.Id, item.Snapshot.FileName, item.Snapshot.ContentType, item.Snapshot.Size, item.Snapshot.Sha256, item.Snapshot.CreatedAt))).ToListAsync(cancellationToken);
        return Ok(attempts);
    }

    [HttpGet("{id:guid}/snapshots/{snapshotId:guid}/download")]
    public async Task<IActionResult> DownloadSnapshot(Guid id, Guid snapshotId, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId) return Forbid();
        var snapshot = await dbContext.DecisionAttempts.AsNoTracking().Where(item => item.SubmissionId == id && item.SnapshotId == snapshotId && dbContext.UserCountries.Any(country => country.UserId == userId && country.CountryCode == item.Submission.CountryCode)).Select(item => new { item.Snapshot.Content, item.Snapshot.ContentType, item.Snapshot.FileName }).SingleOrDefaultAsync(cancellationToken);
        return snapshot is null ? NotFound() : File(snapshot.Content, snapshot.ContentType, snapshot.FileName);
    }

    [HttpGet("{id:guid}/audit")]
    public async Task<ActionResult<IReadOnlyList<AuditEventResponse>>> Audit(Guid id, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId) return Forbid();
        if (!await CanRead(id, userId, cancellationToken)) return NotFound();
        var events = (await dbContext.AuditEvents.AsNoTracking().Where(item => item.SubmissionId == id && dbContext.UserCountries.Any(country => country.UserId == userId && country.CountryCode == item.Submission.CountryCode)).Select(item => new AuditEventResponse(item.Id, item.Action, item.ActorId, item.ActorRole, item.CountryCode, item.FromStatus, item.ToStatus, item.Timestamp, item.DetailsJson)).ToListAsync(cancellationToken)).OrderBy(item => item.Timestamp).ThenBy(item => item.Id).ToList();
        return Ok(events);
    }

    private async Task<Submission?> FindForAction(Guid id, CancellationToken cancellationToken) => await dbContext.Submissions.Include(item => item.DraftDocument).Include(item => item.Attempts).SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

    private async Task<bool> CanRead(Guid id, Guid userId, CancellationToken cancellationToken) => await dbContext.Submissions.AnyAsync(item => item.Id == id && dbContext.UserCountries.Any(country => country.UserId == userId && country.CountryCode == item.CountryCode), cancellationToken);

    private async Task<bool> HasCountryAccess(string countryCode) => (await authorizationService.AuthorizeAsync(User, new CountryResource(countryCode), new CountryAccessRequirement())).Succeeded;

    private static Guid PendingAttemptId(Submission submission) => submission.Attempts.Single(item => item.Outcome == AttemptOutcome.Pending).Id;

    private static bool HasExpectedMagicBytes(string fileName, byte[] content) => Path.GetExtension(fileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
        ? content.Length >= 4 && content.AsSpan(0, 4).SequenceEqual("%PDF"u8)
        : content.Length >= 2 && content.AsSpan(0, 2).SequenceEqual("PK"u8);

    private void AddAudit(Submission submission, string action, Guid actorId, UserRole actorRole, SubmissionStatus? fromStatus, SubmissionStatus? toStatus, DateTimeOffset timestamp) => dbContext.AuditEvents.Add(new AuditEvent { Id = Guid.NewGuid(), SubmissionId = submission.Id, Action = action, ActorId = actorId, ActorRole = actorRole, CountryCode = submission.CountryCode, FromStatus = fromStatus, ToStatus = toStatus, Timestamp = timestamp, DetailsJson = "{}" });

    private async Task SaveAndLog(Submission submission, string action, Guid actorId, UserRole actorRole, SubmissionStatus? fromStatus, SubmissionStatus? toStatus, CancellationToken cancellationToken)
    {
        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Workflow action {Action} completed for submission {SubmissionId} in country {CountryCode} by actor {ActorId} as {ActorRole}: {FromStatus} to {ToStatus}", action, submission.Id, submission.CountryCode, actorId, actorRole, fromStatus, toStatus);
    }

    private static SubmissionResponse ToResponse(Submission item)
    {
        var attempt = item.Attempts.OrderByDescending(candidate => candidate.AttemptNo).FirstOrDefault();
        var approvedAttempt = item.Attempts.SingleOrDefault(candidate => candidate.Id == item.ApprovedAttemptId);
        return new SubmissionResponse(item.Id, item.CountryCode, item.Title, item.Status, item.CreatedById, item.CreatedAt, item.UpdatedAt, item.Version, item.ApprovedAttemptId, item.DistributionRecipientId, item.DistributedAt, item.DistributedById, attempt is null ? null : new DecisionAttemptSummary(attempt.Id, attempt.AttemptNo, attempt.ReviewerId, attempt.Outcome, attempt.SubmittedAt, attempt.DecidedAt, attempt.Comment), approvedAttempt?.SnapshotId);
    }

    private static IDictionary<string, string[]> ToErrors(FluentValidation.Results.ValidationResult result) => result.Errors.GroupBy(item => item.PropertyName).ToDictionary(group => group.Key, group => group.Select(item => item.ErrorMessage).ToArray());

    private static ValidationProblemDetails ValidationDetails(IDictionary<string, string[]> errors)
    {
        var details = new ValidationProblemDetails(errors);
        details.Extensions["code"] = "validation_failed";
        return details;
    }
}
