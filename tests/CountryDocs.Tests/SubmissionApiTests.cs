using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CountryDocs.Api.Controllers;
using CountryDocs.Application;
using CountryDocs.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Routing;

namespace CountryDocs.Tests;

public sealed class SubmissionApiTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private ApiTestFactory factory = null!;

    public Task InitializeAsync()
    {
        factory = new ApiTestFactory();
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        factory.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Happy_path_distributes_submission_and_records_audit()
    {
        var editor = await Client("editor.no@example.test");
        var reviewer = await Client("reviewer.no1@example.test");
        var submission = await Create(editor, "NO");
        await Upload(editor, submission.Id, Pdf("first"));
        var reviewerId = (await Get<List<UserSummary>>(editor, "/api/v1/countries/NO/reviewers")).Single(user => user.Email == "reviewer.no1@example.test").Id;
        await Post(editor, $"/api/v1/submissions/{submission.Id}/submit", new SubmitRequest(reviewerId));
        var approved = await Post<SubmissionResponse>(reviewer, $"/api/v1/submissions/{submission.Id}/approve", new ApproveRequest("Approved"));
        var recipient = (await Get<List<RecipientResponse>>(editor, "/api/v1/countries/NO/recipients")).First();
        var distributed = await Post<SubmissionResponse>(editor, $"/api/v1/submissions/{submission.Id}/distribute", new DistributeRequest(recipient.Id));
        var audit = await Get<List<AuditEventResponse>>(editor, $"/api/v1/submissions/{submission.Id}/audit");

        Assert.Equal(SubmissionStatus.Approved, approved.Status);
        Assert.Equal(SubmissionStatus.Distributed, distributed.Status);
        Assert.Equal(["Created", "DraftUploaded", "Submitted", "Approved", "Distributed"], audit.Select(item => item.Action));
        Assert.All(audit, item => Assert.Equal("NO", item.CountryCode));
        Assert.Equal(UserRole.Reviewer, audit.Single(item => item.Action == "Approved").ActorRole);
        Assert.Equal(SubmissionStatus.PendingReview, audit.Single(item => item.Action == "Approved").FromStatus);
        Assert.Equal(SubmissionStatus.Approved, audit.Single(item => item.Action == "Approved").ToStatus);
    }

    [Fact]
    public async Task Workflow_enums_are_serialized_as_strings()
    {
        var editor = await Client("editor.no@example.test");
        var response = await editor.PostAsJsonAsync("/api/v1/submissions", new CreateSubmissionRequest("NO", "String status"));

        await Ensure(response);
        Assert.Contains("\"status\":\"Draft\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Return_replace_and_resubmit_preserves_the_first_snapshot()
    {
        var editor = await Client("editor.no@example.test");
        var reviewer = await Client("reviewer.no1@example.test");
        var submission = await PendingSubmission(editor);
        await Post(reviewer, $"/api/v1/submissions/{submission.Id}/return", new ReturnRequest("Please revise"));
        var firstAttempt = (await Get<List<DecisionAttemptResponse>>(editor, $"/api/v1/submissions/{submission.Id}/attempts")).Single();
        var firstBytes = await editor.GetByteArrayAsync($"/api/v1/submissions/{submission.Id}/snapshots/{firstAttempt.Snapshot.Id}/download");

        await Upload(editor, submission.Id, Pdf("second"));
        var reviewerId = (await Get<List<UserSummary>>(editor, "/api/v1/countries/NO/reviewers")).First().Id;
        await Post(editor, $"/api/v1/submissions/{submission.Id}/submit", new SubmitRequest(reviewerId));
        var attempts = await Get<List<DecisionAttemptResponse>>(editor, $"/api/v1/submissions/{submission.Id}/attempts");

        Assert.Equal(2, attempts.Count);
        Assert.Equal([1, 2], attempts.Select(item => item.AttemptNo));
        Assert.NotEqual(attempts[0].Snapshot.Id, attempts[1].Snapshot.Id);
        Assert.Equal(firstAttempt.Snapshot.Sha256, attempts[0].Snapshot.Sha256);
        Assert.Equal(firstBytes, await editor.GetByteArrayAsync($"/api/v1/submissions/{submission.Id}/snapshots/{firstAttempt.Snapshot.Id}/download"));
    }

    [Fact]
    public async Task Approval_keeps_the_approved_snapshot()
    {
        var editor = await Client("editor.no@example.test");
        var reviewer = await Client("reviewer.no1@example.test");
        var submission = await PendingSubmission(editor);
        var attempt = (await Get<List<DecisionAttemptResponse>>(editor, $"/api/v1/submissions/{submission.Id}/attempts")).Single();

        var approved = await Post<SubmissionResponse>(reviewer, $"/api/v1/submissions/{submission.Id}/approve", new ApproveRequest(null));

        Assert.Equal(attempt.Id, approved.ApprovedAttemptId);
        Assert.Equal(attempt.Snapshot.Id, approved.ApprovedSnapshotId);
    }

    [Fact]
    public async Task Roles_and_country_scope_are_enforced()
    {
        var editor = await Client("editor.no@example.test");
        var reviewer = await Client("reviewer.no1@example.test");
        var secondReviewer = await Client("reviewer.no2@example.test");
        var seReviewer = await Client("reviewer.se@example.test");
        var seEditor = await Client("editor.se@example.test");
        var submission = await PendingSubmission(editor);
        var recipient = (await Get<List<RecipientResponse>>(editor, "/api/v1/countries/NO/recipients")).First();

        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.PostAsJsonAsync("/api/v1/submissions", new CreateSubmissionRequest("NO", "No"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.PutAsync($"/api/v1/submissions/{submission.Id}/draft-document", File(Pdf("x")))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.PostAsJsonAsync($"/api/v1/submissions/{submission.Id}/submit", new SubmitRequest(Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.PostAsJsonAsync($"/api/v1/submissions/{submission.Id}/distribute", new DistributeRequest(recipient.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.PostAsJsonAsync($"/api/v1/submissions/{submission.Id}/approve", new ApproveRequest(null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.PostAsJsonAsync($"/api/v1/submissions/{submission.Id}/return", new ReturnRequest("No"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await secondReviewer.PostAsJsonAsync($"/api/v1/submissions/{submission.Id}/approve", new ApproveRequest(null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await seReviewer.PostAsJsonAsync($"/api/v1/submissions/{submission.Id}/approve", new ApproveRequest(null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await seEditor.GetAsync($"/api/v1/submissions/{submission.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await seEditor.PutAsync($"/api/v1/submissions/{submission.Id}/draft-document", File(Pdf("x")))).StatusCode);
        Assert.Empty((await Get<PagedResponse<SubmissionResponse>>(seEditor, "/api/v1/submissions")).Items);
    }

    [Fact]
    public async Task Multi_country_editor_can_work_in_both_countries()
    {
        var multi = await Client("editor.multi@example.test");

        var norway = await Create(multi, "NO");
        var sweden = await Create(multi, "SE");
        var list = await Get<PagedResponse<SubmissionResponse>>(multi, "/api/v1/submissions");

        Assert.Contains(list.Items, item => item.Id == norway.Id);
        Assert.Contains(list.Items, item => item.Id == sweden.Id);
    }

    [Fact]
    public async Task Validation_and_workflow_errors_are_rejected()
    {
        var editor = await Client("editor.no@example.test");
        var submission = await Create(editor, "NO");
        var seReviewer = (await Get<List<UserSummary>>(await Client("editor.se@example.test"), "/api/v1/countries/SE/reviewers")).Single();
        var recipient = (await Get<List<RecipientResponse>>(editor, "/api/v1/countries/NO/recipients")).First();
        var seRecipient = (await Get<List<RecipientResponse>>(await Client("editor.se@example.test"), "/api/v1/countries/SE/recipients")).First();

        var reviewerId = (await Get<List<UserSummary>>(editor, "/api/v1/countries/NO/reviewers")).First().Id;
        var submitWithoutDocument = await editor.PostAsJsonAsync($"/api/v1/submissions/{submission.Id}/submit", new SubmitRequest(reviewerId));
        Assert.Equal(HttpStatusCode.Conflict, submitWithoutDocument.StatusCode);
        Assert.Contains("A draft document is required before submission.", await submitWithoutDocument.Content.ReadAsStringAsync());
        await Upload(editor, submission.Id, Pdf("draft"));
        Assert.Equal(HttpStatusCode.BadRequest, (await editor.PostAsJsonAsync($"/api/v1/submissions/{submission.Id}/submit", new SubmitRequest(seReviewer.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await editor.PostAsJsonAsync($"/api/v1/submissions/{submission.Id}/distribute", new DistributeRequest(recipient.Id))).StatusCode);
        await Post(editor, $"/api/v1/submissions/{submission.Id}/submit", new SubmitRequest(reviewerId));
        Assert.Equal(HttpStatusCode.Conflict, (await editor.PutAsync($"/api/v1/submissions/{submission.Id}/draft-document", File(Pdf("late")))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await editor.PostAsJsonAsync($"/api/v1/submissions/{submission.Id}/distribute", new DistributeRequest(seRecipient.Id))).StatusCode);
    }

    [Theory]
    [InlineData("bad.txt", "text/plain", "%PDF-data")]
    [InlineData("bad.pdf", "application/pdf", "not-a-pdf")]
    [InlineData("empty.pdf", "application/pdf", "")]
    public async Task Upload_rejects_invalid_files(string name, string contentType, string content)
    {
        var editor = await Client("editor.no@example.test");
        var submission = await Create(editor, "NO");

        var response = await editor.PutAsync($"/api/v1/submissions/{submission.Id}/draft-document", File(Encoding.UTF8.GetBytes(content), name, contentType));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Upload_rejects_oversized_files()
    {
        var editor = await Client("editor.no@example.test");
        var submission = await Create(editor, "NO");
        var bytes = new byte[10 * 1024 * 1024 + 1];
        "%PDF"u8.CopyTo(bytes);

        var response = await editor.PutAsync($"/api/v1/submissions/{submission.Id}/draft-document", File(bytes));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Concurrent_decisions_allow_exactly_one_success()
    {
        var editor = await Client("editor.no@example.test");
        var reviewer = await Client("reviewer.no1@example.test");
        var submission = await PendingSubmission(editor);
        reviewer.DefaultRequestHeaders.Add("X-Concurrent-Decision-Test", "1");

        var responses = await Task.WhenAll(
            reviewer.PostAsJsonAsync($"/api/v1/submissions/{submission.Id}/approve", new ApproveRequest(null)),
            reviewer.PostAsJsonAsync($"/api/v1/submissions/{submission.Id}/return", new ReturnRequest("Competing decision")));

        Assert.Single(responses, response => response.IsSuccessStatusCode);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Authentication_is_required_except_for_login_and_health()
    {
        using var anonymous = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/submissions")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public void Every_controller_action_is_explicitly_authorized_except_login()
    {
        var controllers = typeof(AuthController).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(Microsoft.AspNetCore.Mvc.ControllerBase)) && !type.IsAbstract);
        var unprotected = controllers.SelectMany(controller => controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(method => method.GetCustomAttributes().OfType<HttpMethodAttribute>().Any())
                .Where(method => controller != typeof(AuthController) || method.Name != nameof(AuthController.Login))
                .Where(method => !method.GetCustomAttributes().OfType<AuthorizeAttribute>().Any() && !controller.GetCustomAttributes().OfType<AuthorizeAttribute>().Any())
                .Select(method => $"{controller.Name}.{method.Name}"))
            .ToArray();

        Assert.Empty(unprotected);
    }

    private async Task<HttpClient> Client(string email)
    {
        var client = factory.CreateClient();
        var login = await Post<LoginResponse>(client, "/api/v1/auth/login", new LoginRequest(email, "Passw0rd!dev"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        return client;
    }

    private async Task<SubmissionResponse> Create(HttpClient client, string countryCode) => await Post<SubmissionResponse>(client, "/api/v1/submissions", new CreateSubmissionRequest(countryCode, $"Submission {Guid.NewGuid():N}"));

    private async Task<SubmissionResponse> PendingSubmission(HttpClient editor)
    {
        var submission = await Create(editor, "NO");
        await Upload(editor, submission.Id, Pdf("pending"));
        var reviewer = (await Get<List<UserSummary>>(editor, "/api/v1/countries/NO/reviewers")).Single(item => item.Email == "reviewer.no1@example.test");
        return await Post<SubmissionResponse>(editor, $"/api/v1/submissions/{submission.Id}/submit", new SubmitRequest(reviewer.Id));
    }

    private static async Task Upload(HttpClient client, Guid id, byte[] content) => await Ensure(client.PutAsync($"/api/v1/submissions/{id}/draft-document", File(content)));

    private static MultipartFormDataContent File(byte[] content, string name = "document.pdf", string contentType = "application/pdf")
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        var form = new MultipartFormDataContent();
        form.Add(file, "file", name);
        return form;
    }

    private static byte[] Pdf(string value) => "%PDF-"u8.ToArray().Concat(Encoding.UTF8.GetBytes(value)).ToArray();

    private static async Task<T> Get<T>(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        await Ensure(response);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private static Task Post(HttpClient client, string url, object body) => Ensure(client.PostAsJsonAsync(url, body));

    private static async Task<T> Post<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        await Ensure(response);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private static async Task Ensure(Task<HttpResponseMessage> responseTask) => await Ensure(await responseTask);

    private static async Task Ensure(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode) throw new Xunit.Sdk.XunitException($"Expected success but received {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }
}
