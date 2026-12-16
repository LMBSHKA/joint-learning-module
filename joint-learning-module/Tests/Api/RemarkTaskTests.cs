using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.DTO.Entries;
using Application.DTO.Remarks;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class RemarkTaskTests
{
    [Fact]
    public async Task CoordinatorAcceptsDuringReviewAndAssigneeSeesTheTaskAcrossViews()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var published = await api.PublishOrbitAsync(cycle);
        var path = Remarks.Card(published.Remark.Id);
        var original = await (await api.SignIn("mila").GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Contains(AllowedAction.AcceptRemark, original.AllowedActions);
        Assert.Null(original.Task);

        var accepted = await api.AcceptOrbitAsync(original);
        Assert.Equal(ReviewState.Open, accepted.Entry.ReviewState);
        Assert.Equal(RemarkState.Accepted, accepted.Remark.State);
        Assert.Equal(original.Version + 1, accepted.Version);
        Assert.Equal(original.Entry.Version, accepted.Entry.Version);
        Assert.DoesNotContain(AllowedAction.AcceptRemark, accepted.AllowedActions);
        Assert.NotNull(accepted.Task);
        Assert.Equal(cycle.Deadlines.ReworkDueAt, accepted.Task.DueAt);
        Assert.Equal(accepted.Task.Assignee, accepted.Remark.Assignee);
        Assert.False(accepted.Remark.IsOverdue);
        var assigned = await (await api.SignIn("oleg").GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.Equal(accepted.Task, assigned.Task);
        Assert.Contains(Role.Assignee, assigned.Entry.Roles);
        var entryUrl = Submission.Card(original.Entry.Id);
        var entry = await (await api.Client.GetAsync(entryUrl)).ReadAsync<Entry>();
        Assert.Equal(assigned.Remark, Assert.Single(entry.Remarks));
        var review = await (await api.SignIn("vera").GetAsync($"{entryUrl}/review")).ReadAsync<Application.DTO.Entries.Review>();
        Assert.Equal(assigned.Remark, Assert.Single(review.Remarks));
        var rework = await api.OpenReworkAsync(cycle, original.Entry);
        Assert.Equal(1, rework.Counts.Open);

        await using var db = database.Open();
        var task = await db.RemarkTasks.SingleAsync();
        Assert.Equal(assigned.Task!.Id, task.Id);
        Assert.Equal(original.Entry.Coordinator.Id, task.CreatedBy);
        await db.RemarkTasks.ExecuteUpdateAsync(s => s.SetProperty(t => t.DueAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
        var overdue = await (await api.SignIn("oleg").GetAsync(path)).ReadAsync<RemarkCard>();
        Assert.True(overdue.Task!.IsOverdue);
        Assert.True(overdue.Remark.IsOverdue);
        Assert.Equal(RemarkState.Accepted, overdue.Remark.State);
    }

    [Fact]
    public async Task AcceptanceRechecksActiveMembershipDeadlinesAndPermission()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var original = await api.PublishOrbitAsync(cycle);
        var path = Remarks.Card(original.Remark.Id);
        var command = $"{path}/accept";
        var options = $"{path}/assignees";
        var coordinator = api.SignIn("mila");
        var candidates = await (await coordinator.GetAsync(options)).ReadAsync<AssigneeOptions>();
        Assert.Equal(2, candidates.Assignees.Length);
        var assignee = candidates.Assignees.Single(u => u.Id != original.Entry.Coordinator.Id);
        var input = new AcceptRemarkInput(candidates.Version, assignee.Id, candidates.ReworkDueAt);
        foreach (var name in new[] { "teacher", "oleg", "vera" })
        {
            var other = api.SignIn(name);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync(options)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync(command, input)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await api.SignIn("ivan").GetAsync(options)).StatusCode);
        api.SignIn("mila");
        var bad = input with { AssigneeId = original.Author.Id, DueAt = candidates.ReworkDueAt.AddSeconds(1) };
        var invalid = await (await coordinator.PostAsJsonAsync(command, bad)).ReadAsync<JsonElement>(HttpStatusCode.BadRequest);
        Assert.True(invalid.GetProperty("errors").TryGetProperty("assigneeId", out _));
        Assert.True(invalid.GetProperty("errors").TryGetProperty("dueAt", out _));
        var past = await coordinator.PostAsJsonAsync(command, input with { DueAt = DateTimeOffset.UtcNow.AddMinutes(-1) });
        Assert.Equal(HttpStatusCode.BadRequest, past.StatusCode);

        await using var db = database.Open();
        await db.Users.Where(u => u.Id == assignee.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Active, false));
        Assert.Equal(HttpStatusCode.BadRequest, (await coordinator.PostAsJsonAsync(command, input)).StatusCode);
        var current = await (await coordinator.GetAsync(options)).ReadAsync<AssigneeOptions>();
        Assert.Equal(original.Entry.Coordinator, Assert.Single(current.Assignees));
        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.ReviewDueAt, DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.Conflict, (await coordinator.GetAsync(options)).StatusCode);
        var expired = await coordinator.PostAsJsonAsync(command, input);
        Assert.Contains("DEADLINE_EXPIRED", await expired.Content.ReadAsStringAsync());
        var unchanged = await db.Remarks.SingleAsync();
        Assert.Equal(RemarkState.New, unchanged.State);
        Assert.Equal(original.Version, unchanged.Version);
        Assert.False(await db.RemarkTasks.AnyAsync());
        Assert.False(await db.AuditLog.AnyAsync(a => a.Action == "acceptRemark"));
    }

    [Fact]
    public async Task ConcurrentAcceptanceDuringReworkCreatesOneTaskAndOneEvent()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var original = await api.PublishOrbitAsync(cycle);
        await api.OpenReworkAsync(cycle, original.Entry);
        var path = Remarks.Card(original.Remark.Id);
        var client = api.SignIn("mila");
        var options = await (await client.GetAsync($"{path}/assignees")).ReadAsync<AssigneeOptions>();
        var command = $"{path}/accept";
        var input = new AcceptRemarkInput(options.Version, options.Assignees[0].Id, options.ReworkDueAt);
        var responses = await Task.WhenAll(client.PostAsJsonAsync(command, input),
            client.PostAsJsonAsync(command, input with { AssigneeId = options.Assignees[1].Id }));
        var accepted = await Assert.Single(responses, r => r.IsSuccessStatusCode).ReadAsync<RemarkCard>();
        var stale = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        var repeat = await client.PostAsJsonAsync(command, input with { ExpectedVersion = accepted.Version });
        Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);
        var current = await (await client.GetAsync($"{path}/assignees")).ReadAsync<AssigneeOptions>();
        Assert.Equal(accepted.Version, current.Version);
        Assert.Equal(options.Assignees, current.Assignees);
        await using var db = database.Open();
        Assert.Equal(accepted.Task!.Assignee.Id, (await db.RemarkTasks.SingleAsync()).AssigneeId);
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "acceptRemark"));
        Assert.Equal(options.Version + 1, (await db.Remarks.SingleAsync()).Version);
    }
}
