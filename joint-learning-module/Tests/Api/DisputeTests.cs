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

public class DisputeTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TeacherSeesBothArgumentsAndTheOriginalClarifications(bool early)
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var published = await api.PublishOrbitAsync(cycle);
        var path = Remarks.Card(published.Remark.Id);
        var clarification = new ClarificationInput(published.Version, "См. таблицу 2");
        var clarified = await (await api.Client.PostAsJsonAsync($"{path}/clarifications", clarification)).ReadAsync<RemarkCard>();
        if (!early)
            await api.OpenReworkAsync(cycle, published.Entry);
        var coordinator = api.SignIn("mila");
        var original = await (await coordinator.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Contains(AllowedAction.DisputeRemark, original.AllowedActions);
        Assert.Null(original.Dispute);
        var input = new DisputeInput(original.Version, "  Данные указаны в приложении  ");
        var disputed = await (await coordinator.PostAsJsonAsync($"{path}/dispute", input)).ReadAsync<RemarkCard>();
        Assert.Equal(RemarkState.Disputed, disputed.Remark.State);
        Assert.Equal(original.Version + 1, disputed.Version);
        Assert.Equal(original.Entry.Version, disputed.Entry.Version);
        Assert.Null(disputed.Task);
        Assert.DoesNotContain(AllowedAction.DisputeRemark, disputed.AllowedActions);
        Assert.DoesNotContain(AllowedAction.AcceptRemark, disputed.AllowedActions);
        var repeated = await coordinator.PostAsJsonAsync($"{path}/dispute", input with { ExpectedVersion = disputed.Version });
        Assert.Contains("TRANSITION_BLOCKED", await repeated.Content.ReadAsStringAsync());
        var teacher = api.SignIn("teacher");
        var card = await (await teacher.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Equal(published.Remark.Problem, card.Remark.Problem);
        Assert.Equal(published.Justification, card.Justification);
        Assert.Equal(published.Author, card.Author);
        Assert.Equal(clarified.Clarifications, card.Clarifications);
        Assert.Equal(disputed.Dispute, card.Dispute);
        Assert.NotNull(card.Dispute);
        Assert.Equal(original.Entry.Coordinator, card.Dispute.Author);
        Assert.Equal(input.Reason.Trim(), card.Dispute.Reason);
        if (early)
            await api.OpenReworkAsync(cycle, published.Entry);
        var check = await (await teacher.GetAsync($"{Workflow.Cycle(cycle.Id)}/readiness?action=close")).ReadAsync<Readiness>();
        Assert.Equal(1, check.Counts.Open);
        Assert.Equal(published.Remark.Id, Assert.Single(check.Blockers).TargetId);
        await using var db = database.Open();
        var audit = await db.AuditLog.SingleAsync(a => a.Action == "disputeRemark");
        Assert.Equal(card.Dispute.Author.Id, audit.ActorId);
        Assert.Equal(card.Dispute.Reason, audit.Reason);
        Assert.Equal(card.Dispute.CreatedAt, audit.CreatedAt);
        Assert.False(await db.RemarkTasks.AnyAsync());
    }

    [Fact]
    public async Task OnlyCoordinatorCanDisputeWithValidReasonAndCurrentVersionBeforeDeadline()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var card = await api.PublishOrbitAsync(cycle);
        var path = Remarks.Card(card.Remark.Id);
        var command = $"{path}/dispute";
        var input = new DisputeInput(card.Version, "Обоснование не учитывает приложение");
        foreach (var name in new[] { "teacher", "oleg", "vera" })
            Assert.Equal(HttpStatusCode.Forbidden, (await api.SignIn(name).PostAsJsonAsync(command, input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.SignIn("ivan").PostAsJsonAsync(command, input)).StatusCode);
        var coordinator = api.SignIn("mila");
        foreach (var reason in new[] { "   ", new string('я', 2001) })
        {
            var invalid = await coordinator.PostAsJsonAsync(command, input with { Reason = reason });
            var error = await invalid.ReadAsync<JsonElement>(HttpStatusCode.BadRequest);
            Assert.True(error.GetProperty("errors").TryGetProperty("reason", out _));
        }
        var stale = await coordinator.PostAsJsonAsync(command, input with { ExpectedVersion = card.Version - 1 });
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        await using var db = database.Open();
        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.ReviewDueAt, DateTimeOffset.UtcNow));
        var expired = await coordinator.PostAsJsonAsync(command, input);
        Assert.Contains("DEADLINE_EXPIRED", await expired.Content.ReadAsStringAsync());
        var current = await (await coordinator.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.DoesNotContain(AllowedAction.DisputeRemark, current.AllowedActions);
        Assert.Equal(card.Version, current.Version);
        Assert.Equal(RemarkState.New, current.Remark.State);
        Assert.Null(current.Dispute);
        Assert.False(await db.AuditLog.AnyAsync(a => a.Action == "disputeRemark"));
    }

    [Fact]
    public async Task ConcurrentAcceptanceAndDisputePersistOnlyTheWinningDecision()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var card = await api.PublishOrbitAsync(cycle);
        var path = Remarks.Card(card.Remark.Id);
        var coordinator = api.SignIn("mila");
        var accept = new AcceptRemarkInput(card.Version, card.Entry.Coordinator.Id, cycle.Deadlines.ReworkDueAt);
        var dispute = new DisputeInput(card.Version, "Таблица есть в приложении");
        var results = await Task.WhenAll(coordinator.PostAsJsonAsync($"{path}/accept", accept),
            coordinator.PostAsJsonAsync($"{path}/dispute", dispute));
        var winner = await Assert.Single(results, r => r.IsSuccessStatusCode).ReadAsync<RemarkCard>();
        var stale = await Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict).ReadAsync<JsonElement>(HttpStatusCode.Conflict);
        Assert.Equal("VERSION_CONFLICT", stale.GetProperty("code").GetString());
        Assert.Equal(winner.Version, stale.GetProperty("currentVersion").GetInt32());
        var saved = await (await coordinator.GetAsync(path)).ReadAsync<RemarkCard>();
        var accepted = results[0].IsSuccessStatusCode;
        Assert.Equal(accepted ? RemarkState.Accepted : RemarkState.Disputed, saved.Remark.State);
        Assert.Equal(card.Version + 1, saved.Version);
        Assert.Equal(accepted, saved.Task != null);
        Assert.Equal(!accepted, saved.Dispute != null);
        await using var db = database.Open();
        var audit = await db.AuditLog.SingleAsync(a => a.Action == "acceptRemark" || a.Action == "disputeRemark");
        Assert.Equal(accepted ? "acceptRemark" : "disputeRemark", audit.Action);
        Assert.Equal(accepted ? 1 : 0, await db.RemarkTasks.CountAsync());
    }
}
