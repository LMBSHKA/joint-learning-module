using System.Net.Http.Json;
using System.Text.Json;
using Application.DTO.Cycles;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class ApiExamplesTests
{
    [Fact]
    public async Task AllOperationsHaveSuccessfulExamplesAndUsableErrorFields()
    {
        await using var api = await ApiHost.StartAsync();
        var doc = await api.SignIn("teacher").GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var paths = doc.GetProperty("paths");
        var operations = paths.EnumerateObject().SelectMany(p => p.Value.EnumerateObject())
            .Select(p => p.Value).ToDictionary(o => o.GetProperty("operationId").GetString()!);
        Assert.Equal(42, operations.Count);
        foreach (var (name, operation) in operations)
        {
            var responses = operation.GetProperty("responses");
            var success = responses.EnumerateObject().Single(r => r.Name.StartsWith('2')).Value;
            var invalid = Response(operation, "400").GetProperty("example");
            Assert.NotEmpty(invalid.GetProperty("errors").EnumerateObject());
            if (name == "getVersionFile")
            {
                var pdf = success.GetProperty("content").GetProperty("application/pdf");
                Assert.Equal("binary", pdf.GetProperty("schema").GetProperty("format").GetString());
                Assert.True(success.GetProperty("headers").TryGetProperty("Content-Disposition", out _));
                continue;
            }
            var media = success.GetProperty("content").GetProperty("application/json");
            Assert.True(media.TryGetProperty("example", out var example), name);
            var reference = media.GetProperty("schema").GetProperty("$ref").GetString()!.Split('/').Last();
            var schema = doc.GetProperty("components").GetProperty("schemas").GetProperty(reference);
            foreach (var required in schema.GetProperty("required").EnumerateArray())
                Assert.True(example.TryGetProperty(required.GetString()!, out _), $"{name}: {required}");
        }

        var created = Response(operations["createCycle"], "201").GetProperty("example").Deserialize<Settings>(Workflow.Json)!;
        var started = Response(operations["startCycle"], "200").GetProperty("example").Deserialize<Cycle>(Workflow.Json)!;
        Assert.Equal(created.Cycle.Id, started.Id);
        Assert.Equal(CycleState.Draft, created.Cycle.State);
        Assert.Equal(CycleState.Submission, started.State);
        Assert.Equal(2, started.Entries.Length);
        var queueOperation = operations["getCycleQueue"];
        var queue = Response(queueOperation, "200").GetProperty("example").Deserialize<CycleQueue>(Workflow.Json)!;
        var overdue = Assert.Single(queue.Entries.SelectMany(item => item.Remarks));
        Assert.Equal(RemarkState.Accepted, overdue.State);
        Assert.True(overdue.IsOverdue);
        Assert.True(overdue.DueAt < queue.NextDueAt);
        Assert.Empty(Assert.Single(queue.Entries, item => item.NoRemarks == true).Remarks);
        var filters = queueOperation.GetProperty("parameters").EnumerateArray()
            .Where(p => p.GetProperty("in").GetString() == "query").Select(p => p.GetProperty("name").GetString());
        Assert.Equal(["overdue", "reviewState", "state", "teamId"], filters.Order());
        var journal = Response(operations["getCycleHistory"], "200").GetProperty("example")
            .Deserialize<CycleHistory>(Workflow.Json)!;
        var clarification = Assert.Single(journal.Items, item => item.Action == "clarifyRemark");
        Assert.False(string.IsNullOrWhiteSpace(clarification.Text));
        var change = Assert.Single(journal.Items, item => item.Action == "reassignTask");
        Assert.Equal(clarification.RemarkId, change.RemarkId);
        Assert.NotEqual(change.PreviousUser, change.CurrentUser);
        Assert.True(change.PreviousDueAt < change.DueAt);
        var inbox = Response(operations["getCycleNotifications"], "200").GetProperty("example")
            .Deserialize<CycleNotifications>(Workflow.Json)!;
        var submission = Assert.Single(inbox.Items, item => item.Action == "submitVersion");
        var reviewDone = Assert.Single(inbox.Items, item => item.Action == "completeReview");
        Assert.Equal(submission.EntryId, reviewDone.EntryId);
        Assert.Equal(submission.WorkVersionId, reviewDone.WorkVersionId);
        Assert.All(inbox.Items, item => Assert.False(string.IsNullOrWhiteSpace(item.Message)));
        var skipped = Response(operations["addException"], "200").GetProperty("example").Deserialize<Readiness>(Workflow.Json)!;
        Assert.Equal(2, skipped.Counts.Exceptions);
        Assert.Equal(IssueTarget.Work, skipped.Exceptions[0].TargetType);
        Assert.Equal(IssueTarget.Review, skipped.Exceptions[1].TargetType);
        Assert.Equal(skipped.Exceptions[0].TargetId, skipped.Exceptions[1].TargetId);
        var preview = Response(operations["checkReadiness"], "200").GetProperty("example").Deserialize<Readiness>(Workflow.Json)!;
        Assert.Equal(1, Assert.Single(preview.OpenRemarks).Number);
        var exceptional = Response(operations["closeWithExceptions"], "200").GetProperty("example").Deserialize<Cycle>(Workflow.Json)!;
        Assert.Equal(CycleState.CompletedWithExceptions, exceptional.State);
        Assert.Equal(1, exceptional.Counts.Exceptions);
        Assert.True(Response(operations["closeWithExceptions"], "400").GetProperty("example")
            .GetProperty("errors").TryGetProperty("exceptions[0].reason", out _));
        var extended = Response(operations["extendDeadline"], "200").GetProperty("example").Deserialize<Cycle>(Workflow.Json)!;
        var extension = Assert.Single(extended.Extensions);
        Assert.Equal(CycleState.Review, extension.Stage);
        Assert.True(extension.PreviousDueAt < extension.DueAt);
        Assert.Equal(extension.DueAt, extended.NextDueAt);
        Assert.Equal(extended.Deadlines.ReviewDueAt, extended.NextDueAt);
        var replaced = Response(operations["replaceAssignment"], "200").GetProperty("example");
        var replacement = replaced.GetProperty("replacements")[0];
        Assert.Equal(replacement.GetProperty("previous").GetProperty("id").GetGuid(),
            replaced.GetProperty("entry").GetProperty("reviewCompletedBy").GetProperty("id").GetGuid());
        Assert.Equal(replacement.GetProperty("current").GetProperty("id").GetGuid(),
            replaced.GetProperty("entry").GetProperty("reviewer").GetProperty("id").GetGuid());

        var existing = Conflict(operations["createCycle"], "CYCLE_EXISTS");
        Assert.Equal(created.Cycle.Id, existing.GetProperty("existingCycleId").GetGuid());
        var changed = Conflict(operations["updateSettings"], "VERSION_CONFLICT");
        Assert.True(changed.GetProperty("currentVersion").GetInt32() > 0);
        var blocked = Conflict(operations["startCycle"], "TRANSITION_BLOCKED");
        Assert.NotEmpty(blocked.GetProperty("blockers").EnumerateArray());
        var expired = Conflict(operations["uploadArtifact"], "DEADLINE_EXPIRED");
        Assert.Equal("DEADLINE_EXPIRED", expired.GetProperty("code").GetString());

        var review = Response(operations["getReview"], "200").GetProperty("example");
        Assert.True(review.GetProperty("reviewVersion").GetProperty("isReviewVersion").GetBoolean());
        Assert.Equal(JsonValueKind.Null, review.GetProperty("noRemarks").ValueKind);
        var completed = Response(operations["completeReview"], "200").GetProperty("example");
        Assert.True(completed.GetProperty("noRemarks").GetBoolean());
        foreach (var name in new[] { "openRework", "closeCycle" })
        {
            var issue = Conflict(operations[name], "TRANSITION_BLOCKED").GetProperty("blockers")[0];
            Assert.Equal("MISSING_REVIEW", issue.GetProperty("code").GetString());
        }
        var closed = Response(operations["closeCycle"], "200").GetProperty("example").Deserialize<Cycle>(Workflow.Json)!;
        Assert.Equal(CycleState.Completed, closed.State);
        Assert.Equal(new Counts(2, 2, 2, 1, 0, 1), closed.Counts);
        var cancelled = Response(operations["cancelCycle"], "200").GetProperty("example").Deserialize<Cycle>(Workflow.Json)!;
        Assert.Equal(CycleState.Cancelled, cancelled.State);
        var result = Response(operations["getCycleResult"], "200").GetProperty("example").Deserialize<CycleResult>(Workflow.Json)!;
        Assert.Equal(cancelled.State, result.Cycle.State);
        Assert.Equal(cancelled.Counts, result.Counts);
        Assert.NotNull(result.ClosedAt);
        Assert.Equal(result.CancellationReason, Assert.Single(result.Exceptions).Reason);
        Assert.True(Response(operations["cancelCycle"], "400").GetProperty("example").GetProperty("errors")
            .TryGetProperty("reason", out _));
        Conflict(operations["cancelCycle"], "TRANSITION_BLOCKED");
        var confirmed = Response(operations["confirmAttempt"], "200").GetProperty("example");
        Assert.Equal("confirmed", confirmed.GetProperty("remark").GetProperty("state").GetString());
        var returned = Response(operations["returnAttempt"], "200").GetProperty("example");
        Assert.Equal("accepted", returned.GetProperty("remark").GetProperty("state").GetString());
        var attempts = confirmed.GetProperty("attempts");
        Assert.Equal("returned", attempts[0].GetProperty("state").GetString());
        Assert.Equal(returned.GetProperty("attempts")[0].GetProperty("returnReason").GetString(),
            attempts[0].GetProperty("returnReason").GetString());
        Assert.Equal("confirmed", attempts[1].GetProperty("state").GetString());
        Assert.Equal(attempts[0].GetProperty("workVersionId").GetGuid(), attempts[1].GetProperty("workVersionId").GetGuid());
        var publish = operations["publishRemark"];
        var key = publish.GetProperty("parameters").EnumerateArray().Single(p => p.GetProperty("in").GetString() == "header");
        Assert.True(key.GetProperty("required").GetBoolean());
        Assert.Equal("Idempotency-Key", key.GetProperty("name").GetString());
        Assert.Equal("IDEMPOTENCY_CONFLICT", Conflict(publish, "IDEMPOTENCY_CONFLICT").GetProperty("code").GetString());
        var remark = Response(publish, "201").GetProperty("example").GetProperty("remark");
        var blocker = Conflict(operations["closeCycle"], "TRANSITION_BLOCKED").GetProperty("blockers")[1];
        Assert.Equal("OPEN_REMARK", blocker.GetProperty("code").GetString());
        Assert.Equal(remark.GetProperty("id").GetGuid(), blocker.GetProperty("targetId").GetGuid());
        var candidates = Response(operations["getAssignees"], "200").GetProperty("example");
        var disputed = Response(operations["disputeRemark"], "200").GetProperty("example");
        Assert.Equal("disputed", disputed.GetProperty("remark").GetProperty("state").GetString());
        Assert.False(string.IsNullOrWhiteSpace(disputed.GetProperty("dispute").GetProperty("reason").GetString()));
        Assert.Equal(JsonValueKind.Null, disputed.GetProperty("task").ValueKind);
        var resolved = Response(operations["resolveDispute"], "200").GetProperty("example");
        Assert.Equal("rejected", resolved.GetProperty("remark").GetProperty("state").GetString());
        Assert.Equal("reject", resolved.GetProperty("resolution").GetProperty("decision").GetString());
        Assert.Equal(JsonValueKind.Null, resolved.GetProperty("task").ValueKind);
        Assert.Equal(JsonValueKind.Null, resolved.GetProperty("withdrawal").ValueKind);
        var withdrawn = Response(operations["withdrawRemark"], "200").GetProperty("example");
        Assert.Equal("rejected", withdrawn.GetProperty("remark").GetProperty("state").GetString());
        Assert.False(withdrawn.GetProperty("task").GetProperty("isActive").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(withdrawn.GetProperty("withdrawal").GetProperty("reason").GetString()));
        var task = Response(operations["acceptRemark"], "200").GetProperty("example").GetProperty("task");
        Assert.Equal(candidates.GetProperty("assignees")[1].GetProperty("id").GetGuid(),
            task.GetProperty("assignee").GetProperty("id").GetGuid());
        var reassigned = Response(operations["reassignTask"], "200").GetProperty("example");
        Assert.Equal(task.GetProperty("dueAt").GetDateTimeOffset(),
            reassigned.GetProperty("task").GetProperty("originalDueAt").GetDateTimeOffset());
        Assert.Equal(task.GetProperty("assignee").GetProperty("id").GetGuid(),
            reassigned.GetProperty("taskChanges")[0].GetProperty("previousAssignee").GetProperty("id").GetGuid());
        var eligible = Response(operations["getRemark"], "200").GetProperty("example").GetProperty("availableVersions");
        var correction = operations["submitAttempt"];
        Assert.Equal(eligible[0].GetProperty("id").GetGuid(),
            Response(correction, "201").GetProperty("example").GetProperty("workVersionId").GetGuid());
        Assert.Contains(correction.GetProperty("parameters").EnumerateArray(),
            p => p.GetProperty("name").GetString() == "Idempotency-Key" && p.GetProperty("required").GetBoolean());
        foreach (var code in new[] { "DEADLINE_EXPIRED", "VERSION_CONFLICT", "IDEMPOTENCY_CONFLICT", "TRANSITION_BLOCKED" })
            Assert.Equal(code, Conflict(correction, code).GetProperty("code").GetString());
    }

    [Fact]
    public async Task ReadinessAndConflictAllowNullOnlyOnNullableIssueFields()
    {
        await using var api = await ApiHost.StartAsync();
        var doc = await api.Client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var schemas = doc.GetProperty("components").GetProperty("schemas");
        var start = doc.GetProperty("paths").GetProperty("/api/v1/cycles/{cycleId}/start").GetProperty("post");
        var example = Conflict(start, "TRANSITION_BLOCKED").GetProperty("blockers")[0];
        Assert.Equal(JsonValueKind.Null, example.GetProperty("team").ValueKind);

        foreach (var name in new[] { "Readiness", "ApiError" })
        {
            var items = schemas.GetProperty(name).GetProperty("properties").GetProperty("blockers").GetProperty("items");
            Assert.Equal("#/components/schemas/Issue", items.GetProperty("$ref").GetString());
        }

        var properties = schemas.GetProperty("Issue").GetProperty("properties");
        foreach (var field in new[] { "field", "targetType", "targetId", "team" })
            Assert.True(AllowsNull(properties.GetProperty(field)), field);
        var teamOptions = properties.GetProperty("team").GetProperty("oneOf");
        Assert.Contains(teamOptions.EnumerateArray(), option =>
            option.TryGetProperty("$ref", out var reference) && reference.GetString() == "#/components/schemas/TeamInfo");
        Assert.False(AllowsNull(properties.GetProperty("message")));
        Assert.False(AllowsNull(properties.GetProperty("code")));
        Assert.False(AllowsNull(schemas.GetProperty("TeamInfo")));
        Assert.False(AllowsNull(schemas.GetProperty("EntrySummary").GetProperty("properties").GetProperty("team")));
    }

    private static bool AllowsNull(JsonElement schema)
    {
        if (schema.TryGetProperty("oneOf", out var options))
            return options.EnumerateArray().Any(AllowsNull);
        if (!schema.TryGetProperty("type", out var type))
            return false;
        return type.ValueKind == JsonValueKind.Array
            ? type.EnumerateArray().Any(t => t.GetString() == "null")
            : type.GetString() == "null";
    }

    private static JsonElement Response(JsonElement operation, string status) =>
        operation.GetProperty("responses").GetProperty(status).GetProperty("content").GetProperty("application/json");

    private static JsonElement Conflict(JsonElement operation, string code) =>
        Response(operation, "409").GetProperty("examples").GetProperty(code).GetProperty("value");

    [Fact]
    public async Task SubmissionDocumentsRequiredKeyEntryVersionAndRetryErrors()
    {
        await using var api = await ApiHost.StartAsync();
        var doc = await api.Client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var paths = doc.GetProperty("paths");
        var submit = paths.GetProperty("/api/v1/entries/{entryId}/versions").GetProperty("post");
        var key = submit.GetProperty("parameters").EnumerateArray().Single(p => p.GetProperty("in").GetString() == "header");
        Assert.Equal("Idempotency-Key", key.GetProperty("name").GetString());
        Assert.True(key.GetProperty("required").GetBoolean());
        Assert.Equal("uuid", key.GetProperty("schema").GetProperty("format").GetString());
        foreach (var code in new[] { "FILE_NOT_READY", "FILE_QUARANTINED", "IDEMPOTENCY_CONFLICT", "VERSION_CONFLICT" })
            Assert.Equal(code, Conflict(submit, code).GetProperty("code").GetString());
        var response = Response(submit, "201").GetProperty("example");
        Assert.Equal(2, response.GetProperty("entry").GetProperty("version").GetInt32());
        var card = paths.GetProperty("/api/v1/entries/{entryId}").GetProperty("get");
        var history = Response(card, "200").GetProperty("example").GetProperty("versions");
        Assert.Equal(2, history[0].GetProperty("number").GetInt32());
        Assert.False(history[0].GetProperty("isReviewVersion").GetBoolean());
        Assert.True(history[1].GetProperty("isReviewVersion").GetBoolean());
        var review = paths.GetProperty("/api/v1/cycles/{cycleId}/open-review").GetProperty("post");
        var missing = Conflict(review, "TRANSITION_BLOCKED").GetProperty("blockers")[0];
        Assert.Equal("MISSING_WORK", missing.GetProperty("code").GetString());
        Assert.Equal("work", missing.GetProperty("targetType").GetString());
    }
}
