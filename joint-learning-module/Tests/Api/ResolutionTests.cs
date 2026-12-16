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

public class ResolutionTests
{
    [Fact]
    public async Task TeacherAcceptsDisputedRemarkWithTaskAndBothArgumentsRemainVisible()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var disputed = await api.DisputeOrbitAsync(await api.PublishOrbitAsync(cycle));
        var path = Remarks.Card(disputed.Remark.Id);
        var teacher = api.SignIn("teacher");
        var card = await (await teacher.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Contains(AllowedAction.ResolveDispute, card.AllowedActions);
        Assert.Contains(AllowedAction.GetAssignees, card.AllowedActions);
        var options = await (await teacher.GetAsync($"{path}/assignees")).ReadAsync<AssigneeOptions>();
        Assert.Equal(2, options.Assignees.Length);
        var input = new ResolveInput(options.Version, DisputeDecision.Accept, "  Требуется обоснование  ",
            options.Assignees[0].Id, options.ReworkDueAt);
        var accepted = await (await teacher.PostAsJsonAsync($"{path}/resolve", input, Workflow.Json)).ReadAsync<RemarkCard>();
        Assert.Equal(disputed.Version + 1, accepted.Version);
        Assert.Equal(RemarkState.Accepted, accepted.Remark.State);
        Assert.DoesNotContain(AllowedAction.ResolveDispute, accepted.AllowedActions);
        Assert.Equal(disputed.Dispute, accepted.Dispute);
        Assert.Equal(disputed.Justification, accepted.Justification);
        Assert.NotNull(accepted.Resolution);
        Assert.Equal(input.Decision, accepted.Resolution.Decision);
        Assert.Equal(input.Reason.Trim(), accepted.Resolution.Reason);
        Assert.Equal(input.AssigneeId, accepted.Resolution.AssigneeId);
        Assert.Equal(input.AssigneeId, accepted.Task!.Assignee.Id);
        Assert.Equal(input.DueAt, accepted.Task.DueAt);
        var author = await (await api.SignIn("vera").GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Equal(accepted.Resolution, author.Resolution);
        Assert.Equal(accepted.Dispute, author.Dispute);
        await using var db = database.Open();
        Assert.Equal(accepted.Resolution.Teacher.Id, (await db.RemarkTasks.SingleAsync()).CreatedBy);
        var audit = await db.AuditLog.SingleAsync(a => a.Action == "resolveDispute");
        Assert.Equal(accepted.Resolution.Teacher.Id, audit.ActorId);
        Assert.Equal(accepted.Resolution.Reason, audit.Reason);
        Assert.Equal("disputed", audit.FromState);
        Assert.Equal("accepted", audit.ToState);
    }

    [Fact]
    public async Task RejectionCountsSeparatelyAndOnlyTheRemainingOpenRemarkBlocksClosure()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var first = await api.PublishOrbitAsync(cycle);
        var extra = Remarks.Input(cycle, first.Entry) with { Problem = "Нет источника" };
        var second = await (await api.Client.PublishAsync(first.Entry.Id, extra, Guid.NewGuid()))
            .ReadAsync<RemarkCard>(HttpStatusCode.Created);
        var disputed = await api.DisputeOrbitAsync(first);
        var rework = await api.OpenReworkAsync(cycle, second.Entry);
        var path = Workflow.Cycle(cycle.Id);
        var check = $"{path}/readiness?action=close";
        var rejected = await RejectAsync(api, disputed);
        Assert.Equal(RemarkState.Rejected, rejected.Remark.State);
        Assert.Null(rejected.Task);
        Assert.Null(rejected.Withdrawal);
        var partial = await (await api.Client.GetAsync(check)).ReadAsync<Readiness>();
        Assert.False(partial.CanProceed);
        Assert.Equal(second.Remark.Id, Assert.Single(partial.Blockers).TargetId);
        Assert.Equal(new Counts(2, 2, 2, 2, 1, 0, 1), partial.Counts);
        var close = new CloseInput(rework.Version);
        Assert.Equal(HttpStatusCode.Conflict, (await api.Client.PostAsJsonAsync($"{path}/close", close)).StatusCode);
        await RejectAsync(api, await api.DisputeOrbitAsync(second));
        var ready = await (await api.Client.GetAsync(check)).ReadAsync<Readiness>();
        Assert.True(ready.CanProceed);
        var totals = new Counts(2, 2, 2, 2, 0, 0, 2);
        Assert.Equal(totals, ready.Counts);
        var closed = await (await api.Client.PostAsJsonAsync($"{path}/close", close)).ReadAsync<Cycle>();
        Assert.Equal(totals, closed.Counts);
        var result = await (await api.Client.GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Equal(totals, result.Counts);
        Assert.NotNull(result.ClosedAt);
        var history = await (await api.SignIn("mila").GetAsync(Remarks.Card(first.Remark.Id))).ReadAsync<RemarkCard>();
        Assert.Equal(disputed.Dispute, history.Dispute);
        Assert.Equal(rejected.Resolution, history.Resolution);
        await using var db = database.Open();
        Assert.False(await db.RemarkTasks.AnyAsync());
    }

    [Fact]
    public async Task ResolutionRequiresTeacherReasonMatchingAssignmentAndUnexpiredStage()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var card = await api.DisputeOrbitAsync(await api.PublishOrbitAsync(cycle));
        var path = Remarks.Card(card.Remark.Id);
        var command = $"{path}/resolve";
        var reject = new ResolveInput(card.Version, DisputeDecision.Reject, "Замечание необоснованно");
        foreach (var name in new[] { "mila", "oleg", "vera" })
        {
            var client = api.SignIn(name);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{path}/assignees")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(command, reject, Workflow.Json)).StatusCode);
        }
        var teacher = api.SignIn("teacher");
        var stale = await teacher.PostAsJsonAsync(command, reject with { ExpectedVersion = card.Version - 1 }, Workflow.Json);
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        var blank = await teacher.PostAsJsonAsync(command, reject with { Reason = "   " }, Workflow.Json);
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        var accept = reject with { Decision = DisputeDecision.Accept };
        var foreign = accept with { AssigneeId = card.Author.Id, DueAt = cycle.Deadlines.ReworkDueAt.AddDays(1) };
        var mixed = reject with { AssigneeId = card.Entry.Coordinator.Id, DueAt = cycle.Deadlines.ReworkDueAt };
        foreach (var invalid in new[] { accept, foreign, mixed })
        {
            var error = await (await teacher.PostAsJsonAsync(command, invalid, Workflow.Json)).ReadAsync<JsonElement>(HttpStatusCode.BadRequest);
            Assert.True(error.GetProperty("errors").TryGetProperty("assigneeId", out _));
            Assert.True(error.GetProperty("errors").TryGetProperty("dueAt", out _));
        }
        await using var db = database.Open();
        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.ReviewDueAt, DateTimeOffset.UtcNow));
        var expired = await teacher.PostAsJsonAsync(command, reject, Workflow.Json);
        Assert.Contains("DEADLINE_EXPIRED", await expired.Content.ReadAsStringAsync());
        Assert.Equal(RemarkState.Disputed, (await db.Remarks.SingleAsync()).State);
        Assert.False(await db.AuditLog.AnyAsync(a => a.Action == "resolveDispute"));
        Assert.False(await db.RemarkTasks.AnyAsync());
    }

    [Fact]
    public async Task FailedTaskInsertRollsBackAcceptanceRevisionAndAudit()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var disputed = await api.DisputeOrbitAsync(await api.PublishOrbitAsync(cycle));
        await using var db = database.Open();
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE remark_tasks ADD CONSTRAINT fail_insert CHECK (false)");
        else
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER fail_insert BEFORE INSERT ON remark_tasks
                BEGIN SELECT RAISE(ABORT, 'task insert failed'); END;
                """);
        var path = Remarks.Card(disputed.Remark.Id);
        var input = new ResolveInput(disputed.Version, DisputeDecision.Accept, "Нужно исправление",
            disputed.Entry.Coordinator.Id, cycle.Deadlines.ReworkDueAt);
        var response = await api.SignIn("teacher").PostAsJsonAsync($"{path}/resolve", input, Workflow.Json);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var saved = await (await api.Client.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Equal(disputed.Version, saved.Version);
        Assert.Equal(RemarkState.Disputed, saved.Remark.State);
        Assert.Equal(disputed.Dispute, saved.Dispute);
        Assert.Null(saved.Resolution);
        Assert.False(await db.AuditLog.AnyAsync(a => a.Action == "resolveDispute"));
        Assert.False(await db.RemarkTasks.AnyAsync());
    }

    [Fact]
    public async Task ParallelResolutionCannotLeaveARejectedRemarkWithATask()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var disputed = await api.DisputeOrbitAsync(await api.PublishOrbitAsync(cycle));
        var command = $"{Remarks.Card(disputed.Remark.Id)}/resolve";
        var teacher = api.SignIn("teacher");
        var accept = new ResolveInput(disputed.Version, DisputeDecision.Accept, "Нужно уточнить выводы",
            disputed.Entry.Coordinator.Id, cycle.Deadlines.ReworkDueAt);
        var reject = new ResolveInput(disputed.Version, DisputeDecision.Reject, "Расчёты достаточны");
        var results = await Task.WhenAll(teacher.PostAsJsonAsync(command, accept, Workflow.Json), teacher.PostAsJsonAsync(command, reject, Workflow.Json));
        var winner = await Assert.Single(results, r => r.IsSuccessStatusCode).ReadAsync<RemarkCard>();
        var loser = Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Contains("VERSION_CONFLICT", await loser.Content.ReadAsStringAsync());
        var accepted = results[0].IsSuccessStatusCode;
        Assert.Equal(accepted ? RemarkState.Accepted : RemarkState.Rejected, winner.Remark.State);
        Assert.Equal(disputed.Version + 1, winner.Version);
        await using var db = database.Open();
        Assert.Equal(accepted ? 1 : 0, await db.RemarkTasks.CountAsync());
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "resolveDispute"));
    }

    private static async Task<RemarkCard> RejectAsync(ApiHost api, RemarkCard card)
    {
        var command = $"{Remarks.Card(card.Remark.Id)}/resolve";
        var input = new ResolveInput(card.Version, DisputeDecision.Reject, "Сведения есть в приложении");
        return await (await api.SignIn("teacher").PostAsJsonAsync(command, input, Workflow.Json)).ReadAsync<RemarkCard>();
    }
}
