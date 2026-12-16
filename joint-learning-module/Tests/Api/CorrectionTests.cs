using System.Net;
using System.Text.Json;
using Application.DTO.Remarks;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class CorrectionTests
{
    [Fact]
    public async Task OnlyTaskAssigneeCanSubmitNewerVersionAndRetriesReturnTheSameReceipt()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var remarkId = card.Remark.Id;
        var path = Remarks.Card(remarkId);
        var version = Assert.Single(card.AvailableVersions);
        Assert.Equal(2, version.Number);
        Assert.Contains(AllowedAction.SubmitAttempt, card.AllowedActions);
        var input = Corrections.Input(card);
        var key = Guid.NewGuid();
        foreach (var name in new[] { "teacher", "mila", "vera" })
        {
            var other = api.SignIn(name);
            var visible = await (await other.GetAsync(path)).ReadAsync<RemarkCard>();
            Assert.Empty(visible.AvailableVersions);
            Assert.DoesNotContain(AllowedAction.SubmitAttempt, visible.AllowedActions);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.AttemptAsync(remarkId, input, key)).StatusCode);
        }
        var assignee = api.SignIn("oleg");
        Assert.Equal(HttpStatusCode.BadRequest, (await assignee.AttemptAsync(remarkId, input, null)).StatusCode);
        var stale = await assignee.AttemptAsync(remarkId, input with { ExpectedVersion = card.Version - 1 }, key);
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        var results = await Task.WhenAll(assignee.AttemptAsync(remarkId, input, key),
            assignee.AttemptAsync(remarkId, input, key));
        var attempt = await results[0].ReadAsync<SubmittedAttempt>(HttpStatusCode.Created);
        Assert.Equal(attempt, await results[1].ReadAsync<SubmittedAttempt>(HttpStatusCode.Created));
        var retry = await (await assignee.AttemptAsync(remarkId, input, key)).ReadAsync<SubmittedAttempt>(HttpStatusCode.Created);
        Assert.Equal(attempt, retry);
        Assert.Equal(card.Version + 1, attempt.Version);
        var changed = await assignee.AttemptAsync(remarkId, input with { Location = "Другая строка" }, key);
        Assert.Contains("IDEMPOTENCY_CONFLICT", await changed.Content.ReadAsStringAsync());
        var pending = await (await assignee.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Equal(RemarkState.InReview, pending.Remark.State);
        Assert.Empty(pending.AvailableVersions);
        var repeated = await assignee.AttemptAsync(remarkId, input with { ExpectedVersion = pending.Version }, Guid.NewGuid());
        Assert.Contains("TRANSITION_BLOCKED", await repeated.Content.ReadAsStringAsync());
        var reviewer = await (await api.SignIn("vera").GetAsync(path)).ReadAsync<RemarkCard>();
        var saved = Assert.Single(reviewer.Attempts);
        Assert.Equal(1, saved.Number);
        Assert.Equal(attempt.Id, saved.Id);
        Assert.Equal(version.Id, saved.WorkVersionId);
        Assert.Equal(version.Number, saved.VersionNumber);
        Assert.Equal(input.Location, saved.Location);
        Assert.Equal(card.Task!.Assignee, saved.Author);
        Assert.Equal(AttemptState.Pending, saved.State);
        await using var db = database.Open();
        Assert.Equal(1, await db.CorrectionAttempts.CountAsync());
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "submitAttempt"));
    }

    [Fact]
    public async Task SubmissionRequiresReworkValidLocationAndNewerVersionOfTheSameEntry()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var card = await api.AcceptOrbitAsync(await api.PublishOrbitAsync(cycle));
        var remarkId = card.Remark.Id;
        var assignee = api.SignIn("oleg");
        var input = new SubmitAttemptInput(card.Version, card.ReviewVersionId, "Страница 3");
        var key = Guid.NewGuid();
        var early = await assignee.AttemptAsync(remarkId, input, key);
        Assert.Contains("TRANSITION_BLOCKED", await early.Content.ReadAsStringAsync());
        var rework = await api.OpenReworkAsync(cycle, card.Entry);
        var vector = rework.Entries.Single(e => e.Id != card.Entry.Id);
        var other = await api.SignIn("ivan").HandInAsync(vector);
        var current = await (await api.SignIn("oleg").GetAsync(Remarks.Card(remarkId))).ReadAsync<RemarkCard>();
        Assert.Empty(current.AvailableVersions);
        Assert.DoesNotContain(AllowedAction.SubmitAttempt, current.AllowedActions);
        var original = await assignee.AttemptAsync(remarkId, input, key);
        Assert.Equal(HttpStatusCode.BadRequest, original.StatusCode);
        var wrong = input with { WorkVersionId = other.Versions[0].Id, Location = "   " };
        var failed = await (await assignee.AttemptAsync(remarkId, wrong, key)).ReadAsync<JsonElement>(HttpStatusCode.BadRequest);
        Assert.True(failed.GetProperty("errors").TryGetProperty("workVersionId", out _));
        Assert.True(failed.GetProperty("errors").TryGetProperty("location", out _));
        await using var db = database.Open();
        Assert.False(await db.CorrectionAttempts.AnyAsync());
        Assert.Equal(RemarkState.Accepted, (await db.Remarks.SingleAsync()).State);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TaskAndReworkDeadlinesIndependentlyPreventSubmission(bool taskExpired)
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        await using var db = database.Open();
        var past = DateTimeOffset.UtcNow.AddSeconds(-1);
        if (taskExpired)
            await db.RemarkTasks.ExecuteUpdateAsync(s => s.SetProperty(t => t.DueAt, past));
        else
            await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.ReworkDueAt, past));
        var refreshed = await (await api.Client.GetAsync(Remarks.Card(card.Remark.Id))).ReadAsync<RemarkCard>();
        Assert.Empty(refreshed.AvailableVersions);
        Assert.DoesNotContain(AllowedAction.SubmitAttempt, refreshed.AllowedActions);
        var response = await api.Client.AttemptAsync(card.Remark.Id, Corrections.Input(card), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("DEADLINE_EXPIRED", await response.Content.ReadAsStringAsync());
        Assert.False(await db.CorrectionAttempts.AnyAsync());
    }

    [Fact]
    public async Task DistinctKeysCannotCreateTwoPendingAttempts()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var input = Corrections.Input(card);
        var results = await Task.WhenAll(api.Client.AttemptAsync(card.Remark.Id, input, Guid.NewGuid()),
            api.Client.AttemptAsync(card.Remark.Id, input with { Location = "Другой абзац" }, Guid.NewGuid()));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        await using var db = database.Open();
        Assert.Equal(1, await db.CorrectionAttempts.CountAsync());
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "submitAttempt"));
    }
}
