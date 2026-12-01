namespace CountryDocs.Domain;

public enum UserRole { Editor, Reviewer }
public enum SubmissionStatus { Draft, PendingReview, Returned, Approved, Distributed }
public enum AttemptOutcome { Pending, Approved, Returned }

public sealed class Country
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public ICollection<UserCountry> UserCountries { get; } = [];
    public ICollection<Recipient> Recipients { get; } = [];
}

public sealed class User
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string Email { get; set; }
    public UserRole Role { get; set; }
    public required string PasswordHash { get; set; }
    public ICollection<UserCountry> UserCountries { get; } = [];
}

public sealed class UserCountry
{
    public Guid UserId { get; set; }
    public required string CountryCode { get; set; }
    public User User { get; set; } = null!;
    public Country Country { get; set; } = null!;
}

public sealed class Recipient
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string CountryCode { get; set; }
    public Country Country { get; set; } = null!;
}

public sealed class Submission
{
    public Guid Id { get; set; }
    public required string CountryCode { get; set; }
    public required string Title { get; set; }
    public Guid CreatedById { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public SubmissionStatus Status { get; set; } = SubmissionStatus.Draft;
    public int Version { get; set; }
    public Guid? ApprovedAttemptId { get; set; }
    public Guid? DistributionRecipientId { get; set; }
    public DateTimeOffset? DistributedAt { get; set; }
    public Guid? DistributedById { get; set; }
    public Country Country { get; set; } = null!;
    public User CreatedBy { get; set; } = null!;
    public DraftDocument? DraftDocument { get; set; }
    public ICollection<DecisionAttempt> Attempts { get; } = [];
    public ICollection<AuditEvent> AuditEvents { get; } = [];

    public void ReplaceDraft(string fileName, string contentType, byte[] content, string sha256, Guid uploadedById, DateTimeOffset uploadedAt)
    {
        EnsureStatus(SubmissionStatus.Draft, SubmissionStatus.Returned);
        DraftDocument ??= new DraftDocument { SubmissionId = Id, FileName = fileName, ContentType = contentType, Content = content, Sha256 = sha256 };
        DraftDocument.FileName = fileName;
        DraftDocument.ContentType = contentType;
        DraftDocument.Content = content;
        DraftDocument.Size = content.LongLength;
        DraftDocument.Sha256 = sha256;
        DraftDocument.UploadedById = uploadedById;
        DraftDocument.UploadedAt = uploadedAt;
        Touch(uploadedAt);
    }

    public DecisionAttempt Submit(Guid reviewerId, Guid submittedById, Guid snapshotId, Guid attemptId, DateTimeOffset submittedAt)
    {
        EnsureStatus(SubmissionStatus.Draft, SubmissionStatus.Returned);
        var draft = DraftDocument ?? throw new InvalidStateTransitionException("A draft document is required before submission.");
        var snapshot = new DocumentSnapshot { Id = snapshotId, FileName = draft.FileName, ContentType = draft.ContentType, Size = draft.Size, Sha256 = draft.Sha256, Content = draft.Content, CreatedAt = submittedAt };
        var attempt = new DecisionAttempt { Id = attemptId, SubmissionId = Id, AttemptNo = Attempts.Count + 1, SnapshotId = snapshotId, Snapshot = snapshot, ReviewerId = reviewerId, SubmittedById = submittedById, SubmittedAt = submittedAt, Outcome = AttemptOutcome.Pending };
        Attempts.Add(attempt);
        Status = SubmissionStatus.PendingReview;
        Touch(submittedAt);
        return attempt;
    }

    public void Approve(Guid attemptId, string? comment, DateTimeOffset decidedAt)
    {
        var attempt = PendingAttempt(attemptId);
        attempt.Outcome = AttemptOutcome.Approved;
        attempt.DecidedAt = decidedAt;
        attempt.Comment = comment;
        ApprovedAttemptId = attempt.Id;
        Status = SubmissionStatus.Approved;
        Touch(decidedAt);
    }

    public void Return(Guid attemptId, string comment, DateTimeOffset decidedAt)
    {
        if (string.IsNullOrWhiteSpace(comment)) throw new InvalidStateTransitionException("A return comment is required.");
        var attempt = PendingAttempt(attemptId);
        attempt.Outcome = AttemptOutcome.Returned;
        attempt.DecidedAt = decidedAt;
        attempt.Comment = comment;
        Status = SubmissionStatus.Returned;
        Touch(decidedAt);
    }

    public void Distribute(Guid recipientId, Guid distributedById, DateTimeOffset distributedAt)
    {
        EnsureStatus(SubmissionStatus.Approved);
        DistributionRecipientId = recipientId;
        DistributedById = distributedById;
        DistributedAt = distributedAt;
        Status = SubmissionStatus.Distributed;
        Touch(distributedAt);
    }

    private DecisionAttempt PendingAttempt(Guid attemptId)
    {
        EnsureStatus(SubmissionStatus.PendingReview);
        return Attempts.SingleOrDefault(item => item.Id == attemptId && item.Outcome == AttemptOutcome.Pending)
            ?? throw new InvalidStateTransitionException("The pending decision attempt was not found.");
    }

    private void EnsureStatus(params SubmissionStatus[] allowed)
    {
        if (!allowed.Contains(Status)) throw new InvalidStateTransitionException($"Cannot perform this action while the submission is {Status}.");
    }

    private void Touch(DateTimeOffset timestamp)
    {
        UpdatedAt = timestamp;
        Version++;
    }
}

public sealed class DraftDocument
{
    public Guid SubmissionId { get; set; }
    public required string FileName { get; set; }
    public required string ContentType { get; set; }
    public long Size { get; set; }
    public required string Sha256 { get; set; }
    public required byte[] Content { get; set; }
    public Guid UploadedById { get; set; }
    public DateTimeOffset UploadedAt { get; set; }
    public Submission Submission { get; set; } = null!;
    public User UploadedBy { get; set; } = null!;
}

public sealed class DecisionAttempt
{
    public Guid Id { get; set; }
    public Guid SubmissionId { get; set; }
    public int AttemptNo { get; set; }
    public Guid SnapshotId { get; set; }
    public Guid ReviewerId { get; set; }
    public Guid SubmittedById { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }
    public AttemptOutcome Outcome { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? Comment { get; set; }
    public Submission Submission { get; set; } = null!;
    public DocumentSnapshot Snapshot { get; set; } = null!;
    public User Reviewer { get; set; } = null!;
    public User SubmittedBy { get; set; } = null!;
}

public sealed class DocumentSnapshot
{
    public Guid Id { get; set; }
    public required string FileName { get; set; }
    public required string ContentType { get; set; }
    public long Size { get; set; }
    public required string Sha256 { get; set; }
    public required byte[] Content { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public ICollection<DecisionAttempt> Attempts { get; } = [];
}

public sealed class AuditEvent
{
    public Guid Id { get; set; }
    public Guid SubmissionId { get; set; }
    public required string Action { get; set; }
    public Guid ActorId { get; set; }
    public UserRole ActorRole { get; set; }
    public required string CountryCode { get; set; }
    public SubmissionStatus? FromStatus { get; set; }
    public SubmissionStatus? ToStatus { get; set; }
    public DateTimeOffset Timestamp { get; set; }
    public required string DetailsJson { get; set; }
    public Submission Submission { get; set; } = null!;
    public User Actor { get; set; } = null!;
}

public sealed class InvalidStateTransitionException(string message) : Exception(message);
