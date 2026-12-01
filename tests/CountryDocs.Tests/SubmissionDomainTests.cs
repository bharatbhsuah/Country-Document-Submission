using CountryDocs.Domain;

namespace CountryDocs.Tests;

public sealed class SubmissionDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(SubmissionStatus.PendingReview)]
    [InlineData(SubmissionStatus.Approved)]
    [InlineData(SubmissionStatus.Distributed)]
    public void ReplaceDraft_rejects_invalid_states(SubmissionStatus status)
    {
        var submission = NewSubmission(status);

        Assert.Throws<InvalidStateTransitionException>(() => submission.ReplaceDraft("document.pdf", "application/pdf", Pdf("one"), "hash", Guid.NewGuid(), Now));
    }

    [Fact]
    public void Submit_creates_incrementing_attempts_and_immutable_snapshots()
    {
        var submission = NewSubmission();
        submission.ReplaceDraft("first.pdf", "application/pdf", Pdf("first"), "first-hash", Guid.NewGuid(), Now);

        var first = submission.Submit(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Now);
        submission.Return(first.Id, "Revise it", Now);
        submission.ReplaceDraft("second.pdf", "application/pdf", Pdf("second"), "second-hash", Guid.NewGuid(), Now);
        var second = submission.Submit(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Now);

        Assert.Equal(1, first.AttemptNo);
        Assert.Equal(2, second.AttemptNo);
        Assert.Equal("first-hash", first.Snapshot.Sha256);
        Assert.Equal("first.pdf", first.Snapshot.FileName);
        Assert.Equal("second-hash", second.Snapshot.Sha256);
    }

    [Fact]
    public void Return_requires_comment_and_approve_tracks_the_approved_attempt()
    {
        var submission = PendingSubmission();
        var attempt = submission.Attempts.Single();

        Assert.Throws<InvalidStateTransitionException>(() => submission.Return(attempt.Id, " ", Now));

        submission.Approve(attempt.Id, "Looks good", Now);

        Assert.Equal(SubmissionStatus.Approved, submission.Status);
        Assert.Equal(attempt.Id, submission.ApprovedAttemptId);
        Assert.Equal(AttemptOutcome.Approved, attempt.Outcome);
    }

    [Fact]
    public void Distribute_is_only_allowed_after_approval()
    {
        var submission = PendingSubmission();

        Assert.Throws<InvalidStateTransitionException>(() => submission.Distribute(Guid.NewGuid(), Guid.NewGuid(), Now));

        var attempt = submission.Attempts.Single();
        submission.Approve(attempt.Id, null, Now);
        submission.Distribute(Guid.NewGuid(), Guid.NewGuid(), Now);

        Assert.Equal(SubmissionStatus.Distributed, submission.Status);
        Assert.NotNull(submission.DistributionRecipientId);
    }

    [Theory]
    [InlineData(SubmissionStatus.Draft)]
    [InlineData(SubmissionStatus.Returned)]
    [InlineData(SubmissionStatus.Approved)]
    [InlineData(SubmissionStatus.Distributed)]
    public void Decide_rejects_invalid_states(SubmissionStatus status)
    {
        var submission = NewSubmission(status);

        Assert.Throws<InvalidStateTransitionException>(() => submission.Approve(Guid.NewGuid(), null, Now));
        Assert.Throws<InvalidStateTransitionException>(() => submission.Return(Guid.NewGuid(), "comment", Now));
    }

    private static Submission PendingSubmission()
    {
        var submission = NewSubmission();
        submission.ReplaceDraft("document.pdf", "application/pdf", Pdf("pending"), "hash", Guid.NewGuid(), Now);
        submission.Submit(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Now);
        return submission;
    }

    private static Submission NewSubmission(SubmissionStatus status = SubmissionStatus.Draft) => new()
    {
        Id = Guid.NewGuid(), CountryCode = "NO", Title = "Test", CreatedById = Guid.NewGuid(), CreatedAt = Now, UpdatedAt = Now, Status = status, Version = 1
    };

    private static byte[] Pdf(string value) => "%PDF-"u8.ToArray().Concat(System.Text.Encoding.UTF8.GetBytes(value)).ToArray();
}
