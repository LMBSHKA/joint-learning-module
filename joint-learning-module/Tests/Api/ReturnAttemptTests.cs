using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.DTO.Cycles;
using Application.DTO.Remarks;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class ReturnAttemptTests
{
    [Fact]
    public async Task ReturnedV2CanBeSubmittedAgainAndBothDecisionsRemainVisibleAfterClosing()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var remarkId = card.Remark.Id;
        var path = Remarks.Card(remarkId);
        var cycle = Workflow.Cycle(card.Cycle.Id);
        var input = Corrections.Input(card);
        var key = Guid.NewGuid();
        var first = await (await api.Client.AttemptAsync(remarkId, input, key))
            .ReadAsync<SubmittedAttempt>(HttpStatusCode.Created);
        var reviewer = api.SignIn("vera");
        var pending = await (await reviewer.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Contains(AllowedAction.ReturnAttempt, pending.AllowedActions);
        var firstPath = Corrections.Attempt(remarkId, first.Id);
        var sendBack = new ReturnAttemptInput(pending.Version, "  Нужна точная строка  ");
        var returned = await (await reviewer.PostAsJsonAsync($"{firstPath}/return", sendBack)).ReadAsync<RemarkCard>();
        Assert.Equal(RemarkState.Accepted, returned.Remark.State);
        Assert.Equal(card.Task, returned.Task);
        Assert.Equal(first.Version + 1, returned.Version);
        var originalDecision = Assert.Single(returned.Attempts);
        Assert.Equal(AttemptState.Returned, originalDecision.State);
        Assert.Equal(sendBack.Reason.Trim(), originalDecision.ReturnReason);
        Assert.Equal(card.Entry.Reviewer, originalDecision.Reviewer);
        Assert.NotNull(originalDecision.DecidedAt);
        Assert.DoesNotContain(AllowedAction.ReturnAttempt, returned.AllowedActions);
        var again = await reviewer.PostAsJsonAsync($"{firstPath}/return", sendBack with { ExpectedVersion = returned.Version });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);

        var blocked = await (await api.SignIn("teacher").GetAsync($"{cycle}/readiness?action=close")).ReadAsync<Readiness>();
        Assert.False(blocked.CanProceed);
        Assert.Equal(remarkId, Assert.Single(blocked.Blockers).TargetId);
        var assignee = api.SignIn("oleg");
        var retry = await (await assignee.AttemptAsync(remarkId, input, key)).ReadAsync<SubmittedAttempt>(HttpStatusCode.Created);
        Assert.Equal(first, retry);
        var revision = await (await assignee.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Equal(returned.Version, revision.Version);
        Assert.Equal(input.WorkVersionId, Assert.Single(revision.AvailableVersions).Id);
        Assert.Contains(AllowedAction.SubmitAttempt, revision.AllowedActions);
        var updated = input with { ExpectedVersion = revision.Version, Location = "Страница 2, строка 18" };
        var reused = await assignee.AttemptAsync(remarkId, updated, key);
        Assert.Contains("IDEMPOTENCY_CONFLICT", await reused.Content.ReadAsStringAsync());
        var second = await (await assignee.AttemptAsync(remarkId, updated, Guid.NewGuid()))
            .ReadAsync<SubmittedAttempt>(HttpStatusCode.Created);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(first.WorkVersionId, second.WorkVersionId);

        api.SignIn("vera");
        var confirm = new ConfirmAttemptInput(second.Version);
        var obsolete = await reviewer.PostAsJsonAsync($"{firstPath}/confirm", confirm);
        Assert.Equal(HttpStatusCode.Conflict, obsolete.StatusCode);
        var current = Corrections.Attempt(remarkId, second.Id);
        var confirmed = await (await reviewer.PostAsJsonAsync($"{current}/confirm", confirm)).ReadAsync<RemarkCard>();
        Assert.Equal(RemarkState.Confirmed, confirmed.Remark.State);
        Assert.Equal(2, confirmed.Attempts.Length);
        Assert.Equal(originalDecision, confirmed.Attempts[0]);
        var decision = confirmed.Attempts[1];
        Assert.Equal(second.Id, decision.Id);
        Assert.Equal(2, decision.Number);
        Assert.Equal(2, decision.VersionNumber);
        Assert.Equal(updated.Location, decision.Location);
        Assert.Equal(AttemptState.Confirmed, decision.State);
        Assert.Null(decision.ReturnReason);
        Assert.NotNull(decision.DecidedAt);
        Assert.Equal(originalDecision.Reviewer, decision.Reviewer);
        var tooLate = await reviewer.PostAsJsonAsync($"{current}/return", sendBack with { ExpectedVersion = confirmed.Version });
        Assert.Equal(HttpStatusCode.Conflict, tooLate.StatusCode);

        var teacher = api.SignIn("teacher");
        var ready = await (await teacher.GetAsync($"{cycle}/readiness?action=close")).ReadAsync<Readiness>();
        Assert.True(ready.CanProceed);
        Assert.Equal(new Counts(2, 2, 2, 1, 0, 1), ready.Counts);
        var closed = await (await teacher.PostAsJsonAsync($"{cycle}/close", new CloseInput(ready.Cycle.Version)))
            .ReadAsync<Cycle>();
        Assert.Equal(CycleState.Completed, closed.State);
        var result = await (await teacher.GetAsync($"{cycle}/result")).ReadAsync<CycleResult>();
        Assert.Equal(ready.Counts, result.Counts);
        Assert.NotNull(result.ClosedAt);
        api.SignIn("oleg");
        var replay = await (await assignee.AttemptAsync(remarkId, input, key)).ReadAsync<SubmittedAttempt>(HttpStatusCode.Created);
        Assert.Equal(first, replay);
        var saved = await (await assignee.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Equal(confirmed.Attempts, saved.Attempts);
        Assert.Equal(confirmed.Version, saved.Version);
        Assert.Empty(saved.AvailableVersions);
        await using var db = database.Open();
        Assert.Equal(2, await db.CorrectionAttempts.CountAsync());
        Assert.Equal(2, await db.WorkVersions.CountAsync(v => v.ReviewEntryId == card.Entry.Id));
        var audit = await db.AuditLog.SingleAsync(a => a.Action == "returnAttempt");
        Assert.Equal(originalDecision.ReturnReason, audit.Reason);
        Assert.Contains(first.Id.ToString(), audit.Changes);
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "confirmAttempt"));
    }

    [Fact]
    public async Task ReturnRequiresCurrentReviewerValidReasonVersionAndDeadline()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var attempt = await api.SubmitCorrectionAsync(card);
        var command = $"{Corrections.Attempt(attempt.RemarkId, attempt.Id)}/return";
        var input = new ReturnAttemptInput(attempt.Version, "Укажите страницу");
        foreach (var name in new[] { "teacher", "mila", "oleg" })
            Assert.Equal(HttpStatusCode.Forbidden, (await api.SignIn(name).PostAsJsonAsync(command, input)).StatusCode);
        var reviewer = api.SignIn("vera");
        var missing = await reviewer.PostAsJsonAsync(command, new { input.ExpectedVersion });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        foreach (var reason in new[] { "  ", new string('я', 2001) })
        {
            var response = await reviewer.PostAsJsonAsync(command, input with { Reason = reason });
            var error = await response.ReadAsync<JsonElement>(HttpStatusCode.BadRequest);
            Assert.True(error.GetProperty("errors").TryGetProperty("reason", out _));
        }
        var stale = await reviewer.PostAsJsonAsync(command, input with { ExpectedVersion = card.Version });
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        await using var db = database.Open();
        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.ReworkDueAt, DateTimeOffset.UtcNow));
        var expired = await reviewer.PostAsJsonAsync(command, input);
        Assert.Contains("DEADLINE_EXPIRED", await expired.Content.ReadAsStringAsync());
        var unchanged = await db.CorrectionAttempts.SingleAsync();
        Assert.Equal(AttemptState.Pending, unchanged.State);
        Assert.Null(unchanged.ReturnReason);
        Assert.Null(unchanged.DecidedAt);
        Assert.Equal(attempt.Version, (await db.Remarks.SingleAsync()).Version);
        Assert.False(await db.AuditLog.AnyAsync(a => a.Action == "returnAttempt"));
    }

    [Fact]
    public async Task ConcurrentReturnAndConfirmationProduceOneConsistentDecision()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var attempt = await api.SubmitCorrectionAsync(card);
        var reviewer = api.SignIn("vera");
        var path = Corrections.Attempt(attempt.RemarkId, attempt.Id);
        var responses = await Task.WhenAll(
            reviewer.PostAsJsonAsync($"{path}/confirm", new ConfirmAttemptInput(attempt.Version)),
            reviewer.PostAsJsonAsync($"{path}/return", new ReturnAttemptInput(attempt.Version, "Уточните место")));
        var winner = await Assert.Single(responses, r => r.IsSuccessStatusCode).ReadAsync<RemarkCard>();
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        var confirmed = responses[0].IsSuccessStatusCode;
        Assert.Equal(attempt.Version + 1, winner.Version);
        Assert.Equal(confirmed ? RemarkState.Confirmed : RemarkState.Accepted, winner.Remark.State);
        var decision = Assert.Single(winner.Attempts);
        Assert.Equal(confirmed ? AttemptState.Confirmed : AttemptState.Returned, decision.State);
        Assert.Equal(confirmed ? null : "Уточните место", decision.ReturnReason);
        await using var db = database.Open();
        var audit = await db.AuditLog.SingleAsync(a => a.Action == "returnAttempt" || a.Action == "confirmAttempt");
        Assert.Equal(confirmed ? "confirmAttempt" : "returnAttempt", audit.Action);
        Assert.Equal(decision.State, (await db.CorrectionAttempts.SingleAsync()).State);
        Assert.Equal(winner.Remark.State, (await db.Remarks.SingleAsync()).State);
    }
}
