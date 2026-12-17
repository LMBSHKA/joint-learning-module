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
using ReviewCard = Application.DTO.Entries.Review;

namespace Tests.Api;

public class QueueTests
{
    [Fact]
    public async Task OverdueTaskKeepsAcceptedStateAndOriginalNumberWhileReworkIsOpen()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var first = await api.PublishOrbitAsync(cycle);
        var extra = Remarks.Input(cycle, first.Entry) with { Problem = "Нет источника" };
        var second = await (await api.Client.PublishAsync(first.Entry.Id, extra, Guid.NewGuid()))
            .ReadAsync<RemarkCard>(HttpStatusCode.Created);
        var accepted = await api.AcceptOrbitAsync(second);
        var rework = await api.OpenReworkAsync(cycle, accepted.Entry);
        var path = $"{Workflow.Cycle(cycle.Id)}/queue";
        var teacher = api.SignIn("teacher");
        Assert.Empty((await QueueAsync(teacher, $"{path}?overdue=true")).Entries);
        await using var db = database.Open();
        var past = DateTimeOffset.UtcNow.AddMinutes(-1);
        await db.RemarkTasks.ExecuteUpdateAsync(s => s.SetProperty(t => t.DueAt, past));
        var auditCount = await db.AuditLog.CountAsync();
        var all = await QueueAsync(teacher, path);
        Assert.Equal(CycleState.Rework, all.Cycle.State);
        Assert.Equal(rework.Deadlines, all.Deadlines);
        Assert.Equal(rework.Deadlines.ReworkDueAt, all.NextDueAt);
        Assert.True(all.NextDueAt > DateTimeOffset.UtcNow);
        Assert.Equal(2, all.Entries.Length);
        var orbit = all.Entries.Single(e => e.Entry.Id == first.Entry.Id);
        Assert.False(orbit.NoRemarks);
        Assert.Equal([first.Remark.Id, second.Remark.Id], orbit.Remarks.Select(r => r.Id));
        var query = $"{path}?teamId={first.Entry.Team.Id}&state=accepted&overdue=true&reviewState=completed";
        var filtered = Assert.Single((await QueueAsync(teacher, query)).Entries);
        Assert.Equal(2, filtered.Entry.RemarkCount);
        var overdue = Assert.Single(filtered.Remarks);
        Assert.Equal(2, overdue.Number);
        Assert.Equal(extra.Problem, overdue.Problem);
        Assert.Equal(accepted.Task!.Assignee, overdue.Assignee);
        Assert.Equal(RemarkState.Accepted, overdue.State);
        Assert.True(overdue.TaskActive);
        Assert.True(overdue.IsOverdue);
        Assert.True(overdue.DueAt < DateTimeOffset.UtcNow);
        var card = await (await teacher.GetAsync(Remarks.Card(overdue.Id))).ReadAsync<RemarkCard>();
        Assert.Equal(card.Remark, overdue);
        Assert.Equal(accepted.Version, card.Version);
        Assert.Empty((await QueueAsync(teacher, $"{path}?state=new&overdue=true")).Entries);
        var current = Assert.Single((await QueueAsync(teacher, $"{path}?overdue=false")).Entries);
        Assert.Equal(first.Remark.Id, Assert.Single(current.Remarks).Id);
        Assert.Equal(auditCount, await db.AuditLog.CountAsync());

        var assignee = Assert.Single((await QueueAsync(api.SignIn("oleg"), query)).Entries);
        Assert.Contains(Role.Assignee, assignee.Entry.Roles);
        var change = new ReassignInput(card.Version, "Олег занят", card.Entry.Coordinator.Id, accepted.Task.DueAt);
        var response = await api.SignIn("mila").PostAsJsonAsync($"{Remarks.Card(overdue.Id)}/reassign", change);
        var updated = await response.ReadAsync<RemarkCard>();
        Assert.Empty((await QueueAsync(api.Client, query)).Entries);
        var assigned = Assert.Single((await QueueAsync(api.Client, $"{path}?state=accepted")).Entries);
        Assert.Contains(Role.Assignee, assigned.Entry.Roles);
        Assert.Equal(updated.Remark, Assert.Single(assigned.Remarks));
        var previous = Assert.Single((await QueueAsync(api.SignIn("oleg"), $"{path}?state=accepted")).Entries);
        Assert.DoesNotContain(Role.Assignee, previous.Entry.Roles);
    }

    [Fact]
    public async Task EmptyOpenAndSkippedReviewsDifferFromExplicitCompletionWithoutRemarks()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        var path = Workflow.Cycle(cycle.Id);
        var queue = $"{path}/queue";
        var open = await QueueAsync(api.Client, queue);
        Assert.Equal(2, open.Entries.Length);
        Assert.All(open.Entries, item =>
        {
            Assert.Empty(item.Remarks);
            Assert.Null(item.CompletedAt);
            Assert.Null(item.NoRemarks);
            Assert.Equal(ReviewState.Open, item.Entry.ReviewState);
        });
        var done = await (await api.SignIn("vera").PostAsJsonAsync(Remarks.Complete(orbit.Id),
            new CompleteReviewInput(orbit.Version, true))).ReadAsync<ReviewCard>();
        var teacher = api.SignIn("teacher");
        var skip = new AddExceptionInput(cycle.Version, IssueTarget.Review, vector.Id, "Рецензент выбыл");
        await (await teacher.PostAsJsonAsync($"{path}/exceptions", skip, Workflow.Json)).ReadAsync<Readiness>();
        var completed = await QueueAsync(teacher, $"{queue}?reviewState=completedWithoutRemarks");
        var item = Assert.Single(completed.Entries);
        Assert.Equal(orbit.Id, item.Entry.Id);
        Assert.Equal(orbit.Reviewer, item.Entry.ReviewCompletedBy);
        Assert.Equal(done.CompletedAt, item.CompletedAt);
        Assert.True(item.NoRemarks);
        Assert.Empty(item.Remarks);
        var skipped = Assert.Single((await QueueAsync(teacher, $"{queue}?teamId={vector.Team.Id}")).Entries);
        Assert.Equal(ReviewState.Excluded, skipped.Entry.ReviewState);
        Assert.Null(skipped.NoRemarks);
        Assert.Null(skipped.CompletedAt);
        Assert.Empty((await QueueAsync(teacher, $"{queue}?teamId={vector.Team.Id}&reviewState=completedWithoutRemarks")).Entries);
    }

    [Fact]
    public async Task QueueUsesCurrentMembershipAndOnlyShowsReadableEntriesBeforeFiltering()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        var path = Workflow.Cycle(cycle.Id);
        var queue = $"{path}/queue";
        var filter = $"{queue}?teamId={orbit.Team.Id}";
        await api.SignIn("mila").HandInAsync(orbit);
        Assert.Empty((await QueueAsync(api.SignIn("vera"), filter)).Entries);
        await api.SignIn("ivan").HandInAsync(vector);
        var opened = await (await api.SignIn("teacher").PostAsJsonAsync($"{path}/open-review",
            new OpenReviewInput(cycle.Version))).ReadAsync<Cycle>();
        var card = await api.PublishOrbitAsync(opened);
        var assigned = Assert.Single((await QueueAsync(api.Client, filter)).Entries);
        Assert.Contains(Role.Reviewer, assigned.Entry.Roles);
        Assert.Null(assigned.Entry.AssignmentReason);
        Assert.Equal(card.Remark, Assert.Single(assigned.Remarks));
        Assert.Empty((await QueueAsync(api.SignIn("ivan"), filter)).Entries);
        var input = new ReplacementInput(card.Entry.Version, AssignmentRole.Reviewer, vector.Coordinator.Id, "Замена");
        var url = $"{Submission.Card(orbit.Id)}/replacements";
        await (await api.SignIn("teacher").PostAsJsonAsync(url, input, Workflow.Json)).ReadAsync<Entry>();
        Assert.Empty((await QueueAsync(api.SignIn("vera"), filter)).Entries);
        var current = Assert.Single((await QueueAsync(api.SignIn("ivan"), filter)).Entries);
        Assert.Equal(vector.Coordinator, current.Entry.Reviewer);
        Assert.Equal(card.Remark, Assert.Single(current.Remarks));
        var own = Assert.Single((await QueueAsync(api.SignIn("mila"), queue)).Entries);
        Assert.Equal(orbit.Id, own.Entry.Id);
        Assert.Contains(Role.Coordinator, own.Entry.Roles);
        await using var db = database.Open();
        await db.TeamMemberships.Where(m => m.UserId == orbit.Coordinator.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.LeftAt, DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.NotFound, (await api.Client.GetAsync(filter)).StatusCode);
    }

    [Fact]
    public async Task PendingAndStoppedTasksDoNotBecomeOverdue()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        await api.SubmitCorrectionAsync(card);
        await using var db = database.Open();
        var past = DateTimeOffset.UtcNow.AddMinutes(-1);
        await db.RemarkTasks.ExecuteUpdateAsync(s => s.SetProperty(t => t.DueAt, past));
        var path = Workflow.Cycle(card.Cycle.Id);
        var queue = $"{path}/queue";
        var teacher = api.SignIn("teacher");
        var pending = Assert.Single((await QueueAsync(teacher, $"{queue}?state=inReview")).Entries);
        var submitted = Assert.Single(pending.Remarks);
        Assert.True(submitted.TaskActive);
        Assert.False(submitted.IsOverdue);
        var cancel = new CancelInput(card.Cycle.Version, "Отмена задания");
        await (await teacher.PostAsJsonAsync($"{path}/cancel", cancel)).ReadAsync<Cycle>();
        var reader = api.SignIn("mila");
        var closed = await QueueAsync(reader, queue);
        Assert.Equal(CycleState.Cancelled, closed.Cycle.State);
        Assert.Null(closed.NextDueAt);
        var saved = Assert.Single(Assert.Single(closed.Entries).Remarks);
        Assert.Equal(RemarkState.Excluded, saved.State);
        Assert.Equal(submitted.Assignee, saved.Assignee);
        Assert.Equal(submitted.DueAt, saved.DueAt);
        Assert.False(saved.TaskActive);
        Assert.False(saved.IsOverdue);
        Assert.Empty((await QueueAsync(reader, $"{queue}?overdue=true")).Entries);
    }

    [Fact]
    public async Task QueueRejectsInvalidFiltersAndRequiresAccessToTheCycle()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var draft = await api.SignIn("teacher").CreateAsync();
        var path = $"{Workflow.Cycle(draft.Cycle.Id)}/queue";
        Assert.Empty((await QueueAsync(api.Client, path)).Entries);
        foreach (var field in new[] { "state", "reviewState", "teamId", "overdue" })
        {
            var bad = await (await api.Client.GetAsync($"{path}?{field}=unknown")).ReadAsync<JsonElement>(HttpStatusCode.BadRequest);
            Assert.Equal("VALIDATION_ERROR", bad.GetProperty("code").GetString());
            Assert.True(bad.GetProperty("errors").TryGetProperty(field, out _));
        }
        Assert.Equal(HttpStatusCode.NotFound, (await api.SignIn("mila").GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.SignIn("teacher", expired: true).GetAsync(path)).StatusCode);
    }

    private static async Task<CycleQueue> QueueAsync(HttpClient client, string path) =>
        await (await client.GetAsync(path)).ReadAsync<CycleQueue>();
}
