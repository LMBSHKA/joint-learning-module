using System.Net;
using System.Net.Http.Json;
using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.DTO.Remarks;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class WithdrawalTests
{
    [Fact]
    public async Task WithdrawalAfterReturnEndsTaskAndPreservesHistoryThroughClosure()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var path = Remarks.Card(card.Remark.Id);
        var cycle = Workflow.Cycle(card.Cycle.Id);
        var command = $"{path}/withdraw";
        var attempt = await api.SubmitCorrectionAsync(card);
        var teacher = api.SignIn("teacher");
        var input = new WithdrawInput(attempt.Version, "  Требование ошибочно  ");
        var pending = await (await teacher.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.DoesNotContain(AllowedAction.WithdrawRemark, pending.AllowedActions);
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsJsonAsync(command, input)).StatusCode);
        var sendBack = new ReturnAttemptInput(attempt.Version, "Укажите строку");
        var correction = Corrections.Attempt(card.Remark.Id, attempt.Id);
        var returned = await (await api.SignIn("vera").PostAsJsonAsync($"{correction}/return", sendBack))
            .ReadAsync<RemarkCard>();
        api.SignIn("teacher");
        var current = await (await teacher.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Contains(AllowedAction.WithdrawRemark, current.AllowedActions);
        Assert.True(current.Task!.IsActive);
        var check = $"{cycle}/readiness?action=close";
        Assert.False((await (await teacher.GetAsync(check)).ReadAsync<Readiness>()).CanProceed);
        var stale = await teacher.PostAsJsonAsync(command, input);
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        var withdraw = input with { ExpectedVersion = returned.Version };
        var withdrawn = await (await teacher.PostAsJsonAsync(command, withdraw)).ReadAsync<RemarkCard>();
        Assert.Equal(returned.Version + 1, withdrawn.Version);
        Assert.Equal(RemarkState.Rejected, withdrawn.Remark.State);
        Assert.False(withdrawn.Remark.TaskActive);
        Assert.Equal(card.Task! with { IsActive = false }, withdrawn.Task);
        Assert.Null(withdrawn.Resolution);
        Assert.Equal(returned.Attempts, withdrawn.Attempts);
        Assert.NotNull(withdrawn.Withdrawal);
        Assert.Equal(input.Reason.Trim(), withdrawn.Withdrawal.Reason);
        Assert.Empty(withdrawn.AllowedActions);
        var repeat = await teacher.PostAsJsonAsync(command, input with { ExpectedVersion = withdrawn.Version });
        Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);

        var assignee = api.SignIn("oleg");
        var history = await (await assignee.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.DoesNotContain(Role.Assignee, history.Entry.Roles);
        Assert.Empty(history.AvailableVersions);
        Assert.Empty(history.AllowedActions);
        var submit = Corrections.Input(card) with { ExpectedVersion = withdrawn.Version };
        var refused = await assignee.AttemptAsync(card.Remark.Id, submit, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var entry = await (await assignee.GetAsync(Submission.Card(card.Entry.Id))).ReadAsync<Entry>();
        Assert.Equal(withdrawn.Remark, Assert.Single(entry.Remarks));
        var reassign = new ReassignInput(withdrawn.Version, "Новый исполнитель", card.Entry.Coordinator.Id);
        var change = await api.SignIn("mila").PostAsJsonAsync($"{path}/reassign", reassign);
        Assert.Equal(HttpStatusCode.Conflict, change.StatusCode);

        api.SignIn("teacher");
        var ready = await (await teacher.GetAsync(check)).ReadAsync<Readiness>();
        Assert.True(ready.CanProceed);
        var totals = new Counts(2, 2, 2, 1, 0, 0, 1);
        Assert.Equal(totals, ready.Counts);
        var closed = await (await teacher.PostAsJsonAsync($"{cycle}/close", new CloseInput(card.Cycle.Version)))
            .ReadAsync<Cycle>();
        Assert.Equal(totals, closed.Counts);
        Assert.Equal(totals, (await (await teacher.GetAsync($"{cycle}/result")).ReadAsync<CycleResult>()).Counts);
        var final = await (await api.SignIn("vera").GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Equal(withdrawn.Withdrawal, final.Withdrawal);
        Assert.Equal(withdrawn.Task, final.Task);
        Assert.Equal(returned.Attempts, final.Attempts);
        await using var db = database.Open();
        Assert.Equal(card.Task!.Id, (await db.RemarkTasks.SingleAsync()).Id);
        Assert.Equal(card.Entry.Coordinator.Id, (await db.AuditLog.SingleAsync(a => a.Action == "acceptRemark")).ActorId);
        var audit = await db.AuditLog.SingleAsync(a => a.Action == "withdrawRemark");
        Assert.Equal(withdrawn.Withdrawal.Teacher.Id, audit.ActorId);
        Assert.Equal(withdrawn.Withdrawal.Reason, audit.Reason);
        Assert.Equal("accepted", audit.FromState);
        Assert.Equal("rejected", audit.ToState);
    }

    [Fact]
    public async Task WithdrawalKeepsDisputeAcceptanceAndReassignment()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var disputed = await api.DisputeOrbitAsync(await api.PublishOrbitAsync(cycle));
        var path = Remarks.Card(disputed.Remark.Id);
        var teacher = api.SignIn("teacher");
        var decision = new ResolveInput(disputed.Version, DisputeDecision.Accept, "Нужно уточнение",
            disputed.Entry.Coordinator.Id, cycle.Deadlines.ReworkDueAt);
        var accepted = await (await teacher.PostAsJsonAsync($"{path}/resolve", decision, Workflow.Json)).ReadAsync<RemarkCard>();
        var input = new WithdrawInput(accepted.Version, "Нашли пояснение");
        Assert.DoesNotContain(AllowedAction.WithdrawRemark, accepted.AllowedActions);
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsJsonAsync($"{path}/withdraw", input)).StatusCode);
        await api.OpenReworkAsync(cycle, accepted.Entry);
        var coordinator = api.SignIn("mila");
        var options = await (await coordinator.GetAsync($"{path}/assignees")).ReadAsync<AssigneeOptions>();
        var oleg = options.Assignees.Single(u => u.Id != accepted.Entry.Coordinator.Id);
        var change = new ReassignInput(accepted.Version, "Олег готов доработать", oleg.Id);
        var reassigned = await (await coordinator.PostAsJsonAsync($"{path}/reassign", change)).ReadAsync<RemarkCard>();
        var withdraw = input with { ExpectedVersion = reassigned.Version };
        var response = await api.SignIn("teacher").PostAsJsonAsync($"{path}/withdraw", withdraw);
        var withdrawn = await response.ReadAsync<RemarkCard>();
        Assert.Equal(disputed.Dispute, withdrawn.Dispute);
        Assert.Equal(accepted.Resolution, withdrawn.Resolution);
        Assert.Equal(DisputeDecision.Accept, withdrawn.Resolution!.Decision);
        Assert.Equal(accepted.Resolution!.Teacher, withdrawn.Withdrawal!.Teacher);
        Assert.Equal(input.Reason, withdrawn.Withdrawal.Reason);
        Assert.Equal(reassigned.TaskChanges, withdrawn.TaskChanges);
        Assert.Equal(reassigned.Task! with { IsActive = false }, withdrawn.Task);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithdrawalRequiresTeacherAndReasonAndUsesStageDeadline(bool expired)
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var path = Remarks.Card(card.Remark.Id);
        var command = $"{path}/withdraw";
        var input = new WithdrawInput(card.Version, "Ошибочное замечание");
        foreach (var name in new[] { "oleg", "mila", "vera" })
        {
            var client = api.SignIn(name);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(command, input)).StatusCode);
        }
        var teacher = api.SignIn("teacher");
        foreach (var reason in new[] { "   ", new string('я', 2001) })
        {
            var invalid = await teacher.PostAsJsonAsync(command, input with { Reason = reason });
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
        await using var db = database.Open();
        var past = DateTimeOffset.UtcNow.AddMinutes(-1);
        await db.RemarkTasks.ExecuteUpdateAsync(s => s.SetProperty(t => t.DueAt, past));
        if (expired)
            await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.ReworkDueAt, past));
        var current = await (await teacher.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.True(current.Task!.IsOverdue);
        Assert.Equal(!expired, current.AllowedActions.Contains(AllowedAction.WithdrawRemark));
        var response = await teacher.PostAsJsonAsync(command, input);
        if (expired)
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.Contains("DEADLINE_EXPIRED", await response.Content.ReadAsStringAsync());
            Assert.Equal(card.Version, (await db.Remarks.SingleAsync()).Version);
            Assert.False(await db.AuditLog.AnyAsync(a => a.Action == "withdrawRemark"));
        }
        else
        {
            var withdrawn = await response.ReadAsync<RemarkCard>();
            Assert.False(withdrawn.Task!.IsActive);
            Assert.False(withdrawn.Remark.IsOverdue);
        }
    }

    [Fact]
    public async Task ConcurrentAttemptAndWithdrawalHaveOneWinner()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        using var assignee = new HttpClient { BaseAddress = api.Client.BaseAddress };
        assignee.DefaultRequestHeaders.Authorization = api.Client.DefaultRequestHeaders.Authorization;
        var teacher = api.SignIn("teacher");
        var path = Remarks.Card(card.Remark.Id);
        var input = new WithdrawInput(card.Version, "Ошибка в критерии");
        var responses = await Task.WhenAll(teacher.PostAsJsonAsync($"{path}/withdraw", input),
            assignee.AttemptAsync(card.Remark.Id, Corrections.Input(card), Guid.NewGuid()));
        Assert.Single(responses, r => r.IsSuccessStatusCode);
        var stale = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        var withdrawn = responses[0].IsSuccessStatusCode;
        var saved = await (await teacher.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Equal(card.Version + 1, saved.Version);
        Assert.Equal(withdrawn ? RemarkState.Rejected : RemarkState.InReview, saved.Remark.State);
        Assert.Equal(withdrawn, saved.Withdrawal != null);
        Assert.Equal(!withdrawn, saved.Task!.IsActive);
        Assert.Equal(withdrawn ? 0 : 1, saved.Attempts.Length);
        await using var db = database.Open();
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "withdrawRemark" || a.Action == "submitAttempt"));
    }
}
