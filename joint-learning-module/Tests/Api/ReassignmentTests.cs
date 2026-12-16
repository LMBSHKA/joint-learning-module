using System.Net;
using System.Net.Http.Json;
using Application.DTO.Entries;
using Application.DTO.Remarks;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class ReassignmentTests
{
    [Fact]
    public async Task ChangingOnlyAssigneeTransfersSubmissionRightsAndPreservesOriginalAssignment()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var path = Remarks.Card(card.Remark.Id);
        var coordinator = api.SignIn("mila");
        var options = await (await coordinator.GetAsync($"{path}/assignees")).ReadAsync<AssigneeOptions>();
        var mila = options.Assignees.Single(u => u.Id == card.Entry.Coordinator.Id);
        var input = new ReassignInput(options.Version, "  Олег занят  ", mila.Id);
        var response = await coordinator.PostAsJsonAsync($"{path}/reassign", input);
        var changed = await response.ReadAsync<RemarkCard>();
        Assert.Equal(card.Version + 1, changed.Version);
        Assert.Equal(card.Task!.Id, changed.Task!.Id);
        Assert.Equal(mila.Id, changed.Task.CreatedBy);
        Assert.Equal(card.Task.Assignee, changed.Task.OriginalAssignee);
        Assert.Equal(card.Task.DueAt, changed.Task.OriginalDueAt);
        Assert.Equal(card.Task.DueAt, changed.Task.DueAt);
        Assert.Equal(mila, changed.Task.Assignee);
        Assert.Equal(mila, changed.Remark.Assignee);
        Assert.Contains(Role.Assignee, changed.Entry.Roles);
        Assert.Contains(AllowedAction.ReassignTask, changed.AllowedActions);
        Assert.Contains(AllowedAction.SubmitAttempt, changed.AllowedActions);
        var change = Assert.Single(changed.TaskChanges);
        Assert.Equal(input.Reason.Trim(), change.Reason);
        Assert.Equal(changed.Version, change.Version);
        Assert.Equal(mila, change.Author);
        Assert.Equal(mila, change.Assignee);
        Assert.Equal(card.Task.Assignee, change.PreviousAssignee);
        var stale = await coordinator.PostAsJsonAsync($"{path}/reassign", input);
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());

        var previous = api.SignIn("oleg");
        var current = await (await previous.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.DoesNotContain(Role.Assignee, current.Entry.Roles);
        Assert.DoesNotContain(AllowedAction.SubmitAttempt, current.AllowedActions);
        Assert.Empty(current.AvailableVersions);
        var submit = Corrections.Input(changed);
        var denied = await previous.AttemptAsync(card.Remark.Id, submit, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var entry = await (await previous.GetAsync(Submission.Card(card.Entry.Id))).ReadAsync<Entry>();
        Assert.Equal(changed.Remark, Assert.Single(entry.Remarks));
        var attempt = await api.SignIn("mila").AttemptAsync(card.Remark.Id, submit, Guid.NewGuid());
        var saved = await attempt.ReadAsync<SubmittedAttempt>(HttpStatusCode.Created);
        var pending = await (await coordinator.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Equal(change, Assert.Single(pending.TaskChanges));
        Assert.DoesNotContain(AllowedAction.ReassignTask, pending.AllowedActions);
        var blocked = input with { ExpectedVersion = saved.Version, AssigneeId = card.Task.Assignee.Id };
        Assert.Equal(HttpStatusCode.Conflict, (await coordinator.PostAsJsonAsync($"{path}/reassign", blocked)).StatusCode);
    }

    [Fact]
    public async Task EditingTeacherAssignmentKeepsResolutionAndOrderedHistory()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var disputed = await api.DisputeOrbitAsync(await api.PublishOrbitAsync(cycle));
        var path = Remarks.Card(disputed.Remark.Id);
        var teacher = api.SignIn("teacher");
        var options = await (await teacher.GetAsync($"{path}/assignees")).ReadAsync<AssigneeOptions>();
        var mila = disputed.Entry.Coordinator;
        var oleg = options.Assignees.Single(u => u.Id != mila.Id);
        var decision = new ResolveInput(options.Version, DisputeDecision.Accept, "Обоснование необходимо",
            oleg.Id, options.ReworkDueAt);
        var accepted = await (await teacher.PostAsJsonAsync($"{path}/resolve", decision, Workflow.Json)).ReadAsync<RemarkCard>();
        var command = $"{path}/reassign";
        var due = options.ReworkDueAt.AddHours(-2);
        var shorten = new ReassignInput(accepted.Version, "Оставим время на проверку", DueAt: due);
        var coordinator = api.SignIn("mila");
        Assert.Equal(HttpStatusCode.Conflict, (await coordinator.PostAsJsonAsync(command, shorten)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await coordinator.GetAsync($"{path}/assignees")).StatusCode);
        await api.OpenReworkAsync(cycle, accepted.Entry);
        api.SignIn("mila");
        var updated = await (await coordinator.PostAsJsonAsync(command, shorten)).ReadAsync<RemarkCard>();
        Assert.Equal(oleg, updated.Task!.Assignee);
        Assert.Equal(due, updated.Remark.DueAt);
        var replace = new ReassignInput(updated.Version, "Смена исполнителя", mila.Id, options.ReworkDueAt);
        await (await coordinator.PostAsJsonAsync(command, replace)).ReadAsync<RemarkCard>();
        var card = await (await api.SignIn("teacher").GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Equal(accepted.Resolution, card.Resolution);
        Assert.Equal(accepted.Resolution!.Teacher.Id, card.Task!.CreatedBy);
        Assert.Equal(options.ReworkDueAt, card.Task.OriginalDueAt);
        Assert.Equal(oleg, card.Task.OriginalAssignee);
        Assert.Equal(mila, card.Task.Assignee);
        Assert.Equal(2, card.TaskChanges.Length);
        Assert.Equal(Assert.Single(updated.TaskChanges), card.TaskChanges[0]);
        Assert.Equal(options.ReworkDueAt, card.TaskChanges[0].PreviousDueAt);
        Assert.Equal(due, card.TaskChanges[0].DueAt);
        Assert.Equal(due, card.TaskChanges[1].PreviousDueAt);
        Assert.Equal(options.ReworkDueAt, card.TaskChanges[1].DueAt);
        Assert.All(card.TaskChanges, change => Assert.Equal(mila, change.Author));
        await using var db = database.Open();
        Assert.Equal(2, await db.AuditLog.CountAsync(a => a.Action == "reassignTask" && a.ActorId == mila.Id));
        Assert.Equal(accepted.Task!.Id, (await db.RemarkTasks.SingleAsync()).Id);
    }

    [Fact]
    public async Task ReassignmentValidatesChangesAndCanRenewOverdueTaskBeforeStageDeadline()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var path = Remarks.Card(card.Remark.Id);
        var command = $"{path}/reassign";
        var input = new ReassignInput(card.Version, "Олег занят", card.Entry.Coordinator.Id);
        foreach (var name in new[] { "teacher", "oleg", "vera" })
        {
            var other = api.SignIn(name);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"{path}/assignees")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync(command, input)).StatusCode);
        }
        var client = api.SignIn("mila");
        var due = card.Task!.DueAt;
        var past = DateTimeOffset.UtcNow.AddMinutes(-1);
        foreach (var bad in new[]
        {
            input with { Reason = "  " }, input with { Reason = new string('я', 2001) },
            input with { AssigneeId = null }, input with { AssigneeId = card.Task.Assignee.Id, DueAt = due },
            input with { AssigneeId = card.Author.Id }, input with { DueAt = due.AddSeconds(1) },
            input with { DueAt = past }
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(command, bad)).StatusCode);

        await using var db = database.Open();
        await db.RemarkTasks.ExecuteUpdateAsync(s => s.SetProperty(t => t.DueAt, past));
        var overdue = await (await client.GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.True(overdue.Task!.IsOverdue);
        Assert.Contains(AllowedAction.ReassignTask, overdue.AllowedActions);
        Assert.Empty(overdue.TaskChanges);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(command, input)).StatusCode);
        var renew = input with { DueAt = due };
        var renewed = await (await client.PostAsJsonAsync(command, renew)).ReadAsync<RemarkCard>();
        Assert.False(renewed.Task!.IsOverdue);
        Assert.Equal(overdue.Task.DueAt, renewed.Task.OriginalDueAt);
        Assert.Contains(AllowedAction.SubmitAttempt, renewed.AllowedActions);
        var back = new ReassignInput(renewed.Version, "Вернуть задачу", card.Task.Assignee.Id);
        await db.Users.Where(u => u.Id == card.Task.Assignee.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Active, false));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(command, back)).StatusCode);
        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.ReworkDueAt, past));
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync($"{path}/assignees")).StatusCode);
        var expired = await client.PostAsJsonAsync(command, back);
        Assert.Contains("DEADLINE_EXPIRED", await expired.Content.ReadAsStringAsync());
        Assert.Equal(renewed.Version, (await db.Remarks.SingleAsync()).Version);
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "reassignTask"));
    }

    [Fact]
    public async Task ConcurrentReassignmentAndAttemptAdvanceTheRemarkOnce()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        using var assignee = new HttpClient { BaseAddress = api.Client.BaseAddress };
        assignee.DefaultRequestHeaders.Authorization = api.Client.DefaultRequestHeaders.Authorization;
        var coordinator = api.SignIn("mila");
        var input = new ReassignInput(card.Version, "Исполнитель сменился", card.Entry.Coordinator.Id);
        var submit = assignee.AttemptAsync(card.Remark.Id, Corrections.Input(card), Guid.NewGuid());
        var change = coordinator.PostAsJsonAsync($"{Remarks.Card(card.Remark.Id)}/reassign", input);
        await Task.WhenAll(submit, change);
        var reassigned = (await change).StatusCode == HttpStatusCode.OK;
        if (reassigned)
            Assert.True((await submit).StatusCode is HttpStatusCode.Conflict or HttpStatusCode.Forbidden);
        else
        {
            Assert.Equal(HttpStatusCode.Conflict, (await change).StatusCode);
            Assert.Equal(HttpStatusCode.Created, (await submit).StatusCode);
        }
        await using var db = database.Open();
        var remark = await db.Remarks.SingleAsync();
        Assert.Equal(card.Version + 1, remark.Version);
        Assert.Equal(reassigned ? RemarkState.Accepted : RemarkState.InReview, remark.State);
        Assert.Equal(reassigned ? input.AssigneeId : card.Task!.Assignee.Id, (await db.RemarkTasks.SingleAsync()).AssigneeId);
        Assert.Equal(!reassigned, await db.CorrectionAttempts.AnyAsync());
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "reassignTask" || a.Action == "submitAttempt"));
    }
}
