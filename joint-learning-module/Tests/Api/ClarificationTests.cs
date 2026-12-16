using System.Net;
using System.Net.Http.Json;
using Application.DTO.Entries;
using Application.DTO.Remarks;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class ClarificationTests
{
    [Fact]
    public async Task AuthorAddsHistoryBeforeAndAfterCompletionWithoutChangingThePublishedText()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var original = await api.PublishOrbitAsync(cycle);
        var card = Remarks.Card(original.Remark.Id);
        var command = $"{card}/clarifications";
        var firstInput = new ClarificationInput(original.Version, "  На второй странице  ");
        Assert.Contains(AllowedAction.ClarifyRemark, original.AllowedActions);
        Assert.Empty(original.Clarifications);
        var reviewer = api.Client;
        var first = await (await reviewer.PostAsJsonAsync(command, firstInput)).ReadAsync<RemarkCard>();
        Assert.Equal("На второй странице", Assert.Single(first.Clarifications).Text);
        Assert.Equal(original.Version + 1, first.Version);
        Assert.Equal(original.Entry.Version, first.Entry.Version);
        var complete = Remarks.Complete(first.Entry.Id);
        var completed = await reviewer.PostAsJsonAsync(complete, new CompleteReviewInput(first.Entry.Version));
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        var next = new ClarificationInput(first.Version, "Под таблицей");
        var second = await (await reviewer.PostAsJsonAsync(command, next)).ReadAsync<RemarkCard>();
        Assert.Equal(ReviewState.Completed, second.Entry.ReviewState);
        Assert.Equal(first.Version + 1, second.Version);
        Assert.Equal(["На второй странице", "Под таблицей"], second.Clarifications.Select(c => c.Text));
        Assert.All(second.Clarifications, item => Assert.Equal(original.Author, item.Author));
        var stale = await reviewer.PostAsJsonAsync(command, next);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());

        foreach (var name in new[] { "teacher", "mila", "oleg" })
        {
            var client = api.SignIn(name);
            var visible = await (await client.GetAsync(card)).ReadAsync<RemarkCard>();
            Assert.Equal(original.Remark, visible.Remark);
            Assert.Equal(original.Justification, visible.Justification);
            Assert.Equal(second.Clarifications, visible.Clarifications);
            Assert.DoesNotContain(AllowedAction.ClarifyRemark, visible.AllowedActions);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(command, next)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await api.SignIn("ivan").GetAsync(card)).StatusCode);
        await using var db = database.Open();
        Assert.Equal(2, await db.AuditLog.CountAsync(a => a.Action == "clarifyRemark"));
        Assert.Equal(original.Remark.Problem, (await db.Remarks.SingleAsync()).Problem);
        await db.ReviewerAssignments.Where(a => a.ReviewEntryId == original.Entry.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.EndedAt, DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.NotFound, (await api.SignIn("vera").GetAsync(card)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.Client.PostAsJsonAsync(command, next)).StatusCode);
    }

    [Fact]
    public async Task ClarificationsRespectStageDeadlinesClosureAndConcurrentVersionChecks()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var original = await api.PublishOrbitAsync(cycle);
        await api.OpenReworkAsync(cycle, original.Entry);
        var reviewer = api.SignIn("vera");
        var card = Remarks.Card(original.Remark.Id);
        var command = $"{card}/clarifications";
        var input = new ClarificationInput(original.Version, "Укажите номер таблицы");
        var invalid = await reviewer.PostAsJsonAsync(command, input with { Text = "  " });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var responses = await Task.WhenAll(reviewer.PostAsJsonAsync(command, input),
            reviewer.PostAsJsonAsync(command, input with { Text = "Укажите номер главы" }));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        var saved = await Assert.Single(responses, r => r.IsSuccessStatusCode).ReadAsync<RemarkCard>();
        Assert.Single(saved.Clarifications);
        var next = input with { ExpectedVersion = saved.Version };
        await using var db = database.Open();
        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.ReworkDueAt, DateTimeOffset.UtcNow));
        var expired = await reviewer.PostAsJsonAsync(command, next);
        Assert.Equal(HttpStatusCode.Conflict, expired.StatusCode);
        Assert.Contains("DEADLINE_EXPIRED", await expired.Content.ReadAsStringAsync());
        var readOnly = await (await reviewer.GetAsync(card)).ReadAsync<RemarkCard>();
        Assert.DoesNotContain(AllowedAction.ClarifyRemark, readOnly.AllowedActions);

        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.State, CycleState.Completed)
            .SetProperty(c => c.ClosedAt, DateTimeOffset.UtcNow));
        var closed = await reviewer.PostAsJsonAsync(command, next);
        Assert.Equal(HttpStatusCode.Conflict, closed.StatusCode);
        Assert.Contains("TRANSITION_BLOCKED", await closed.Content.ReadAsStringAsync());
        Assert.Equal(saved.Version, (await db.Remarks.SingleAsync()).Version);
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "clarifyRemark"));
    }
}
