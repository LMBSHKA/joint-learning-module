using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Application.DTO.Artifacts;
using Application.DTO.Auth;
using Application.DTO.Courses;
using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.DTO.Remarks;
using Application.DTO.Teams;
using Tests.Support;
using ReviewCard = Application.DTO.Entries.Review;

namespace Tests.Api;

public class ContractTests
{
    private sealed record Endpoint(string Method, string Path, string Id, Type? Response, Type? Request = null,
        int Status = 200);

    // Independent of controller attributes, route helpers and OpenAPI. Keep the operation order from the plan.
    private static readonly Endpoint[] Plan =
    [
        new("GET", "/me", "getMe", typeof(Me)),
        new("GET", "/assignments/{assignmentId}", "getAssignment", typeof(AssignmentCard)),
        new("GET", "/cycles", "getMyCycles", typeof(MyCycles)),
        new("GET", "/cycles/{cycleId}", "getCycle", typeof(Cycle)),
        new("GET", "/courses/{courseId}/teams", "getTeamOptions", typeof(TeamOptions)),
        new("POST", "/assignments/{assignmentId}/cycles", "createCycle", typeof(Settings), typeof(SettingsInput), 201),
        new("GET", "/cycles/{cycleId}/settings", "getSettings", typeof(Settings)),
        new("PUT", "/cycles/{cycleId}/settings", "updateSettings", typeof(Settings), typeof(UpdateSettings)),
        new("PUT", "/cycles/{cycleId}/entries", "replaceEntries", typeof(Settings), typeof(UpdateEntries)),
        new("GET", "/cycles/{cycleId}/readiness", "checkReadiness", typeof(Readiness)),
        new("POST", "/cycles/{cycleId}/start", "startCycle", typeof(Cycle), typeof(StartInput)),
        new("POST", "/entries/{entryId}/replacements", "replaceAssignment", typeof(Entry), typeof(ReplacementInput)),
        new("POST", "/cycles/{cycleId}/extensions", "extendDeadline", typeof(Cycle), typeof(ExtendDeadlineInput)),
        new("GET", "/entries/{entryId}", "getEntry", typeof(Entry)),
        new("POST", "/entries/{entryId}/artifacts", "uploadArtifact", typeof(ArtifactInfo), Status: 202),
        new("GET", "/artifacts/{artifactId}", "getArtifact", typeof(ArtifactInfo)),
        new("POST", "/entries/{entryId}/versions", "submitVersion", typeof(Entry), typeof(SubmitVersionInput), 201),
        new("GET", "/versions/{versionId}/file", "getVersionFile", null),
        new("POST", "/cycles/{cycleId}/open-review", "openReview", typeof(Cycle), typeof(OpenReviewInput)),
        new("GET", "/entries/{entryId}/review", "getReview", typeof(ReviewCard)),
        new("POST", "/entries/{entryId}/review/complete", "completeReview", typeof(ReviewCard), typeof(CompleteReviewInput)),
        new("POST", "/entries/{entryId}/remarks", "publishRemark", typeof(RemarkCard), typeof(PublishRemarkInput), 201),
        new("POST", "/cycles/{cycleId}/open-rework", "openRework", typeof(Cycle), typeof(OpenReworkInput)),
        new("GET", "/remarks/{remarkId}", "getRemark", typeof(RemarkCard)),
        new("POST", "/remarks/{remarkId}/clarifications", "clarifyRemark", typeof(RemarkCard), typeof(ClarificationInput)),
        new("GET", "/remarks/{remarkId}/assignees", "getAssignees", typeof(AssigneeOptions)),
        new("POST", "/remarks/{remarkId}/accept", "acceptRemark", typeof(RemarkCard), typeof(AcceptRemarkInput)),
        new("POST", "/remarks/{remarkId}/reassign", "reassignTask", typeof(RemarkCard), typeof(ReassignInput)),
        new("POST", "/remarks/{remarkId}/dispute", "disputeRemark", typeof(RemarkCard), typeof(DisputeInput)),
        new("POST", "/remarks/{remarkId}/resolve", "resolveDispute", typeof(RemarkCard), typeof(ResolveInput)),
        new("POST", "/remarks/{remarkId}/withdraw", "withdrawRemark", typeof(RemarkCard), typeof(WithdrawInput)),
        new("POST", "/remarks/{remarkId}/attempts", "submitAttempt", typeof(SubmittedAttempt), typeof(SubmitAttemptInput), 201),
        new("POST", "/remarks/{remarkId}/attempts/{attemptId}/confirm", "confirmAttempt", typeof(RemarkCard), typeof(ConfirmAttemptInput)),
        new("POST", "/remarks/{remarkId}/attempts/{attemptId}/return", "returnAttempt", typeof(RemarkCard), typeof(ReturnAttemptInput)),
        new("GET", "/cycles/{cycleId}/queue", "getCycleQueue", typeof(CycleQueue)),
        new("GET", "/cycles/{cycleId}/history", "getCycleHistory", typeof(CycleHistory)),
        new("GET", "/cycles/{cycleId}/notifications", "getCycleNotifications", typeof(CycleNotifications)),
        new("POST", "/cycles/{cycleId}/exceptions", "addException", typeof(Readiness), typeof(AddExceptionInput)),
        new("POST", "/cycles/{cycleId}/close", "closeCycle", typeof(Cycle), typeof(CloseInput)),
        new("POST", "/cycles/{cycleId}/close-with-exceptions", "closeWithExceptions", typeof(Cycle), typeof(CloseWithExceptionsInput)),
        new("POST", "/cycles/{cycleId}/cancel", "cancelCycle", typeof(Cycle), typeof(CancelInput)),
        new("GET", "/cycles/{cycleId}/result", "getCycleResult", typeof(CycleResult)),
        new("POST", "/auth/register", "register", typeof(AuthResponse), typeof(RegisterInput), 201),
        new("POST", "/auth/login", "login", typeof(AuthResponse), typeof(LoginInput)),
        new("POST", "/auth/refresh", "refresh", typeof(AuthResponse), typeof(SessionInput)),
        new("POST", "/auth/logout", "logout", null, typeof(SessionInput), 204)
    ];

    private static readonly JsonSerializerOptions Strict = new(Workflow.Json)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    [Fact]
    public async Task PublishedOperationsMatchAllPlannedRoutesAndExamples()
    {
        await using var api = await ApiHost.StartAsync();
        var doc = await api.Client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var components = doc.GetProperty("components");
        var schemes = components.GetProperty("securitySchemes");
        Assert.Equal("bearer", schemes.GetProperty("LocalSession").GetProperty("scheme").GetString());
        var security = doc.GetProperty("security");
        var actual = doc.GetProperty("paths").EnumerateObject()
            .SelectMany(p => p.Value.EnumerateObject(), (p, m) => (Key: (m.Name.ToUpperInvariant(), p.Name), m.Value))
            .ToDictionary(item => item.Key, item => item.Value);
        Assert.Equal("JWT", schemes.GetProperty("LocalSession").GetProperty("bearerFormat").GetString());
        var cookie = schemes.GetProperty("RefreshCookie");
        Assert.Equal("cookie", cookie.GetProperty("in").GetString());
        Assert.Equal("jl_refresh", cookie.GetProperty("name").GetString());
        Assert.Equal(42 + 4, Plan.Length);
        Assert.Equal(Plan.Length, actual.Count);
        var names = new HashSet<string>();
        foreach (var endpoint in Plan)
        {
            var path = "/api/v1" + endpoint.Path;
            Assert.True(actual.Remove((endpoint.Method, path), out var operation), $"{endpoint.Method} {path}");
            Assert.Equal(endpoint.Id, operation.GetProperty("operationId").GetString());
            Assert.True(names.Add(endpoint.Id), endpoint.Id);
            foreach (var field in new[] { "description", "summary" })
                Assert.False(string.IsNullOrWhiteSpace(operation.GetProperty(field).GetString()), endpoint.Id);
            var auth = operation.TryGetProperty("security", out var local) ? local : security;
            var requirement = Assert.Single(auth.EnumerateArray());
            if (endpoint.Id is "register" or "login")
                Assert.Empty(requirement.EnumerateObject());
            else
                Assert.True(requirement.TryGetProperty(endpoint.Id is "refresh" or "logout" ? "RefreshCookie" : "LocalSession", out _), endpoint.Id);
            var schemas = components.GetProperty("schemas");
            if (endpoint.Request != null)
                CheckJson(operation.GetProperty("requestBody"), schemas, endpoint.Request);
            if (endpoint.Id == "uploadArtifact")
            {
                CheckPdfUpload(operation.GetProperty("requestBody"));
                foreach (var status in new[] { "409", "413", "415" })
                    Assert.True(operation.GetProperty("responses").TryGetProperty(status, out _));
            }
            var responses = operation.GetProperty("responses");
            var success = responses.EnumerateObject().Single(r => r.Name.StartsWith('2'));
            Assert.Equal(endpoint.Status.ToString(), success.Name);
            if (endpoint.Path.StartsWith("/auth/"))
                Assert.True(success.Value.GetProperty("headers").TryGetProperty("Set-Cookie", out _));
            if (endpoint.Response != null)
                CheckJson(success.Value, schemas, endpoint.Response);
            else if (endpoint.Id == "logout")
                Assert.False(success.Value.TryGetProperty("content", out _));
            else
            {
                var pdf = Assert.Single(success.Value.GetProperty("content").EnumerateObject());
                Assert.Equal("application/pdf", pdf.Name);
                CheckBinary(pdf.Value.GetProperty("schema"));
                Assert.True(success.Value.GetProperty("headers").TryGetProperty("Content-Disposition", out _));
            }
            CheckErrors(responses, endpoint);
        }
        Assert.Empty(actual);
    }

    private static void CheckPdfUpload(JsonElement body)
    {
        Assert.True(body.GetProperty("required").GetBoolean());
        var form = Assert.Single(body.GetProperty("content").EnumerateObject());
        Assert.Equal("multipart/form-data", form.Name);
        var schema = form.Value.GetProperty("schema");
        Assert.Equal("object", schema.GetProperty("type").GetString());
        Assert.Equal("file", Assert.Single(schema.GetProperty("required").EnumerateArray()).GetString());
        var file = Assert.Single(schema.GetProperty("properties").EnumerateObject());
        Assert.Equal("file", file.Name);
        CheckBinary(file.Value);
        var encoding = form.Value.GetProperty("encoding").GetProperty("file");
        Assert.Equal("application/pdf", encoding.GetProperty("contentType").GetString());
    }

    private static void CheckBinary(JsonElement schema)
    {
        Assert.Equal("string", schema.GetProperty("type").GetString());
        Assert.Equal("binary", schema.GetProperty("format").GetString());
    }

    private static void CheckJson(JsonElement body, JsonElement schemas, Type type)
    {
        var json = body.GetProperty("content").GetProperty("application/json");
        Assert.Equal($"#/components/schemas/{type.Name}", json.GetProperty("schema").GetProperty("$ref").GetString());
        var schema = schemas.GetProperty(type.Name);
        if (type == typeof(SessionInput))
        {
            var empty = Assert.Single(schema.GetProperty("examples").EnumerateArray());
            Assert.Empty(empty.EnumerateObject());
            Assert.True(body.GetProperty("required").GetBoolean());
            return;
        }
        var example = json.GetProperty("example");
        foreach (var field in schema.GetProperty("required").EnumerateArray())
            Assert.True(example.TryGetProperty(field.GetString()!, out _), $"{type.Name}: {field}");
        Assert.NotNull(example.Deserialize(type, Strict));
    }

    private static void CheckErrors(JsonElement responses, Endpoint endpoint)
    {
        string[] required = endpoint.Path.StartsWith("/auth/")
            ? ["400", endpoint.Id == "register" ? "409" : "401", "413", "415", "500"]
            : ["400", "401", "403", "404", "500"];
        if (endpoint.Path.StartsWith("/auth/"))
            Assert.Equal(endpoint.Id != "logout", responses.TryGetProperty("429", out _));
        foreach (var status in required)
            Assert.True(responses.TryGetProperty(status, out _), status);
        foreach (var error in responses.EnumerateObject().Where(r => !r.Name.StartsWith('2')))
        {
            var media = error.Value.GetProperty("content").GetProperty("application/json");
            Assert.Equal("#/components/schemas/ApiError", media.GetProperty("schema").GetProperty("$ref").GetString());
            JsonElement[] examples = media.TryGetProperty("example", out var single)
                ? [single]
                : media.GetProperty("examples").EnumerateObject().Select(e => e.Value.GetProperty("value")).ToArray();
            Assert.NotEmpty(examples);
            foreach (var example in examples)
            {
                foreach (var key in new[] { "code", "message", "traceId" })
                    Assert.False(string.IsNullOrWhiteSpace(example.GetProperty(key).GetString()));
                if (error.Name == "400")
                    Assert.NotEmpty(example.GetProperty("errors").EnumerateObject());
            }
        }
    }

    [Fact]
    public async Task EveryLearningRouteRequiresAnAuthenticatedSessionBeforeProcessingInput()
    {
        await using var api = await ApiHost.StartAsync();
        foreach (var endpoint in Plan.Where(e => !e.Path.StartsWith("/auth/")))
        {
            var path = "/api/v1" + Regex.Replace(endpoint.Path, @"\{\w+\}", _ => Guid.NewGuid().ToString());
            using var request = new HttpRequestMessage(new HttpMethod(endpoint.Method), path);
            if (endpoint.Request != null)
                request.Content = JsonContent.Create(new { });
            else if (endpoint.Id == "uploadArtifact")
                request.Content = new MultipartFormDataContent();
            using var response = await api.Client.SendAsync(request);
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{endpoint.Id}: {response.StatusCode}");
            var error = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("SESSION_EXPIRED", error.GetProperty("code").GetString());
        }
    }
}
