using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.DTO.Remarks;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class RemarkTests
{
    [Fact]
    public async Task TeamImmediatelySeesBothRemarksAndOpenItemsPreventClosing()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var first = await api.PublishOrbitAsync(cycle);
        Assert.Equal(RemarkState.New, first.Remark.State);
        Assert.Equal(first.Entry.Reviewer, first.Author);
        Assert.Equal(first.Entry.ReviewVersionId, first.ReviewVersionId);
        Assert.Equal(cycle.Criteria[0], first.Remark.Criterion);
        Assert.Equal(1, first.Remark.Number);
        var entryId = first.Entry.Id;
        var url = Remarks.Card(first.Remark.Id);
        var team = await (await api.SignIn("mila").GetAsync(Submission.Card(entryId))).ReadAsync<Entry>();
        Assert.Equal(first.Remark, Assert.Single(team.Remarks));
        foreach (var name in new[] { "teacher", "mila", "oleg", "vera" })
        {
            var card = await (await api.SignIn(name).GetAsync(url)).ReadAsync<RemarkCard>();
            Assert.Equal(first.Remark, card.Remark);
            Assert.Equal(first.Justification, card.Justification);
            if (name != "teacher")
                Assert.Null(card.Entry.AssignmentReason);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await api.SignIn("ivan").GetAsync(url)).StatusCode);
        var reviewer = api.SignIn("vera");
        var next = Remarks.Input(cycle, first.Entry) with { Problem = "Нет источников" };
        var second = await (await reviewer.PublishAsync(entryId, next, Guid.NewGuid()))
            .ReadAsync<RemarkCard>(HttpStatusCode.Created);
        Assert.Equal(2, second.Remark.Number);
        var complete = Remarks.Complete(entryId);
        var invalid = await reviewer.PostAsJsonAsync(complete, new CompleteReviewInput(second.Entry.Version, true));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var rework = await api.OpenReworkAsync(cycle, second.Entry);
        var counts = new Counts(2, 2, 2, 2, 2);
        Assert.Equal(counts, rework.Counts);
        Assert.Equal(ReviewState.Completed, rework.Entries.Single(e => e.Id == entryId).ReviewState);
        var path = Workflow.Cycle(cycle.Id);
        var check = await (await api.Client.GetAsync($"{path}/readiness?action=close")).ReadAsync<Readiness>();
        Assert.Equal(counts, check.Counts);
        Assert.False(check.CanProceed);
        Assert.Equal(2, check.Blockers.Length);
        Assert.All(check.Blockers, issue => Assert.Equal(IssueTarget.Remark, issue.TargetType));
        Assert.Equal(first.Remark.Id, check.Blockers[0].TargetId);
        Assert.Equal(second.Remark.Id, check.Blockers[1].TargetId);
        var blocked = await api.Client.PostAsJsonAsync($"{path}/close", new CloseInput(rework.Version));
        var error = await blocked.ReadAsync<JsonElement>(HttpStatusCode.Conflict);
        Assert.Equal("OPEN_REMARK", error.GetProperty("blockers")[0].GetProperty("code").GetString());
        var preview = await (await api.Client.GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Equal(counts, preview.Counts);
        Assert.Null(preview.ClosedAt);
        var review = await (await api.SignIn("vera").GetAsync($"{Submission.Card(entryId)}/review"))
            .ReadAsync<Application.DTO.Entries.Review>();
        Assert.False(review.NoRemarks);
        Assert.Equal(2, review.Remarks.Length);
        Assert.DoesNotContain(AllowedAction.PublishRemark, review.Entry.AllowedActions);
        var late = await api.Client.PublishAsync(entryId, Remarks.Input(cycle, review.Entry), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        await using var db = database.Open();
        var completion = await db.ReviewCompletions.SingleAsync(c => c.ReviewEntryId == entryId);
        Assert.Equal(2, completion.RemarkCount);
        Assert.Equal(2, await db.AuditLog.CountAsync(a => a.Action == "publishRemark"));
        Assert.False(await db.AuditLog.AnyAsync(a => a.Action == "close"));
    }

    [Fact]
    public async Task SimultaneousRetriesProduceOneRemarkAndRejectKeyReuseWithChangedBody()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var entry = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var input = Remarks.Input(cycle, entry);
        var key = Guid.NewGuid();
        var reviewer = api.SignIn("vera");
        var responses = await Task.WhenAll(reviewer.PublishAsync(entry.Id, input, key),
            reviewer.PublishAsync(entry.Id, input, key));
        var first = await responses[0].ReadAsync<RemarkCard>(HttpStatusCode.Created);
        var replay = await responses[1].ReadAsync<RemarkCard>(HttpStatusCode.Created);
        Assert.Equal(first.Remark.Id, replay.Remark.Id);
        Assert.Equal(entry.Version + 1, replay.Entry.Version);
        var changed = await reviewer.PublishAsync(entry.Id, input with { Justification = "Другое" }, key);
        Assert.Contains("IDEMPOTENCY_CONFLICT", await changed.Content.ReadAsStringAsync());
        var stale = await reviewer.PublishAsync(entry.Id, input, Guid.NewGuid());
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        var completed = await reviewer.PostAsJsonAsync(Remarks.Complete(entry.Id), new CompleteReviewInput(first.Entry.Version));
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        var retry = await (await reviewer.PublishAsync(entry.Id, input, key)).ReadAsync<RemarkCard>(HttpStatusCode.Created);
        Assert.Equal(first.Remark.Id, retry.Remark.Id);
        var late = await reviewer.PublishAsync(entry.Id, Remarks.Input(cycle, retry.Entry), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        await using var db = database.Open();
        var saved = await db.Remarks.SingleAsync();
        Assert.Equal(entry.ReviewVersionId, saved.WorkVersionId);
        Assert.Equal(entry.Reviewer!.Id, saved.AuthorId);
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "publishRemark"));
    }

    [Fact]
    public async Task ReviewCompletionAndPublicationCompeteForTheSameEntryVersion()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var entry = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var reviewer = api.SignIn("vera");
        var results = await Task.WhenAll(reviewer.PostAsJsonAsync(Remarks.Complete(entry.Id),
                new CompleteReviewInput(entry.Version)), reviewer.PublishAsync(entry.Id, Remarks.Input(cycle, entry), Guid.NewGuid()));
        Assert.Single(results, r => r.IsSuccessStatusCode);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        await using var db = database.Open();
        Assert.Equal(1, await db.Remarks.CountAsync() + await db.ReviewCompletions.CountAsync());
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "publishRemark" || a.Action == "completeReview"));
    }

    [Fact]
    public async Task PublicationRequiresReviewerValidCriterionTextKeyAndUnexpiredDeadline()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var entry = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var input = Remarks.Input(cycle, entry);
        var key = Guid.NewGuid();
        foreach (var name in new[] { "mila", "teacher", "oleg", "ivan" })
            Assert.Equal(HttpStatusCode.Forbidden, (await api.SignIn(name).PublishAsync(entry.Id, input, key)).StatusCode);
        var reviewer = api.SignIn("vera");
        Assert.Equal(HttpStatusCode.BadRequest, (await reviewer.PublishAsync(entry.Id, input, null)).StatusCode);
        var bad = input with { CriterionId = Guid.NewGuid(), Problem = "  ", Justification = "" };
        var response = await reviewer.PublishAsync(entry.Id, bad, key);
        var invalid = await response.ReadAsync<JsonElement>(HttpStatusCode.BadRequest);
        foreach (var field in new[] { "problem", "justification", "criterionId" })
            Assert.True(invalid.GetProperty("errors").TryGetProperty(field, out _));
        await using var db = database.Open();
        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.ReviewDueAt, DateTimeOffset.UtcNow));
        var expired = await reviewer.PublishAsync(entry.Id, input, key);
        Assert.Equal(HttpStatusCode.Conflict, expired.StatusCode);
        Assert.Contains("DEADLINE_EXPIRED", await expired.Content.ReadAsStringAsync());
        Assert.False(await db.Remarks.AnyAsync());
    }
}
