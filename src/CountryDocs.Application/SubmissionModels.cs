using CountryDocs.Domain;

namespace CountryDocs.Application;

public interface ICurrentUser
{
    Guid? Id { get; }
    UserRole? Role { get; }
    IReadOnlySet<string> Countries { get; }
}

public sealed record CreateSubmissionRequest(string CountryCode, string Title);

public sealed record SubmissionListQuery(SubmissionStatus? Status, string? CountryCode, int Page = 1, int PageSize = 20);

public sealed record SubmissionResponse(
    Guid Id,
    string CountryCode,
    string Title,
    SubmissionStatus Status,
    Guid CreatedById,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int Version,
    Guid? ApprovedAttemptId,
    Guid? DistributionRecipientId,
    DateTimeOffset? DistributedAt,
    Guid? DistributedById,
    DecisionAttemptSummary? CurrentAttempt = null,
    Guid? ApprovedSnapshotId = null);

public sealed record DecisionAttemptSummary(Guid Id, int AttemptNo, Guid ReviewerId, AttemptOutcome Outcome, DateTimeOffset SubmittedAt, DateTimeOffset? DecidedAt, string? Comment);

public sealed record SubmitRequest(Guid ReviewerId);
public sealed record ApproveRequest(string? Comment);
public sealed record ReturnRequest(string Comment);
public sealed record DistributeRequest(Guid RecipientId);

public sealed record SnapshotMetadataResponse(Guid Id, string FileName, string ContentType, long Size, string Sha256, DateTimeOffset CreatedAt);
public sealed record DecisionAttemptResponse(Guid Id, int AttemptNo, Guid ReviewerId, Guid SubmittedById, DateTimeOffset SubmittedAt, AttemptOutcome Outcome, DateTimeOffset? DecidedAt, string? Comment, SnapshotMetadataResponse Snapshot);
public sealed record AuditEventResponse(Guid Id, string Action, Guid ActorId, UserRole ActorRole, string CountryCode, SubmissionStatus? FromStatus, SubmissionStatus? ToStatus, DateTimeOffset Timestamp, string DetailsJson);

public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public sealed record UserSummary(Guid Id, string Name, string Email);

public sealed record RecipientResponse(Guid Id, string Name, string CountryCode);
