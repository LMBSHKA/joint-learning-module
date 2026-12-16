using System.Net;
using System.Net.Http.Json;
using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.DTO.Remarks;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;
using ReviewCard = Application.DTO.Entries.Review;

namespace Tests.Api;

public class DeadlineTests
{
    [Fact]
    public async Task ExpiredReviewCanResumePublicationWithoutChangingStageOrEntryVersion()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var path = Workflow.Cycle(cycle.Id);
        var review = $"{Submission.Card(orbit.Id)}/review";
        var now = WholeSecond();
        var expired = now.AddHours(-1);
        await using var db = database.Open();
        await db.ReviewCycles.ExecuteUpdateAsync(s => s
            .SetProperty(c => c.SubmissionDueAt, now.AddDays(-1))
            .SetProperty(c => c.ReviewDueAt, expired));
        var reviewer = api.SignIn("vera");
        var before = await (await reviewer.GetAsync(review)).ReadAsync<ReviewCard>();
        Assert.DoesNotContain(AllowedAction.PublishRemark, before.Entry.AllowedActions);
        var publication = Remarks.Input(cycle, orbit);
        var key = Guid.NewGuid();
        var denied = await reviewer.PublishAsync(orbit.Id, publication, key);
        Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
        Assert.Contains("DEADLINE_EXPIRED", await denied.Content.ReadAsStringAsync());
        var teacher = api.SignIn("teacher");
        var old = await (await teacher.GetAsync(path)).ReadAsync<Cycle>();
        Assert.Contains(AllowedAction.ExtendDeadline, old.AllowedActions);
        var input = new ExtendDeadlineInput(old.Version, now.AddHours(6).ToOffset(TimeSpan.FromHours(5)), "  Консультация  ");
        var updated = await (await teacher.PostAsJsonAsync($"{path}/extensions", input)).ReadAsync<Cycle>();
        Assert.Equal(old.Version + 1, updated.Version);
        Assert.Equal(CycleState.Review, updated.State);
        Assert.Equal(old.Deadlines with { ReviewDueAt = input.DueAt }, updated.Deadlines);
        Assert.Equal(input.DueAt, updated.NextDueAt);
        Assert.Equal(TimeSpan.Zero, updated.Deadlines.ReviewDueAt.Offset);
        var change = Assert.Single(updated.Extensions);
        Assert.Equal(CycleState.Review, change.Stage);
        Assert.Equal(expired, change.PreviousDueAt);
        Assert.Equal(input.DueAt, change.DueAt);
        Assert.Equal(input.Reason.Trim(), change.Reason);
        Assert.Equal(updated.Version, change.Version);
        var settings = await (await teacher.GetAsync($"{path}/settings")).ReadAsync<Settings>();
        Assert.Equal(updated.Deadlines, settings.Deadlines);
        Assert.Equal(updated.Version, settings.Cycle.Version);
        var list = await (await teacher.GetAsync($"/api/v1/cycles?courseId={cycle.Course.Id}")).ReadAsync<MyCycles>();
        Assert.Equal(input.DueAt, Assert.Single(list.Items).NextDueAt);
        var audit = await db.AuditLog.SingleAsync(a => a.Action == "extendDeadline");
        Assert.Equal(change.Teacher.Id, audit.ActorId);
        Assert.Equal(change.Reason, audit.Reason);
        var student = await (await api.SignIn("vera").GetAsync(path)).ReadAsync<Cycle>();
        Assert.Empty(student.Extensions);
        Assert.DoesNotContain(AllowedAction.ExtendDeadline, student.AllowedActions);
        Assert.Equal(updated.Deadlines, student.Deadlines);
        var after = await (await reviewer.GetAsync(review)).ReadAsync<ReviewCard>();
        Assert.Equal(before.Entry.Version, after.Entry.Version);
        Assert.Equal(updated.Deadlines, after.Deadlines);
        Assert.Contains(AllowedAction.PublishRemark, after.Entry.AllowedActions);
        await (await reviewer.PublishAsync(orbit.Id, publication, key)).ReadAsync<RemarkCard>(HttpStatusCode.Created);
    }

    [Fact]
    public async Task ExtendingSubmissionRestoresHandoverAndHistorySurvivesStageChanges()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var path = Workflow.Cycle(cycle.Id);
        var now = WholeSecond();
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        await using var db = database.Open();
        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.SubmissionDueAt, now.AddHours(-1)));
        var url = Submission.Card(orbit.Id);
        var before = await (await api.SignIn("mila").GetAsync(url)).ReadAsync<Entry>();
        Assert.DoesNotContain(AllowedAction.UploadFile, before.Summary.AllowedActions);
        var input = new ExtendDeadlineInput(cycle.Version, now.AddHours(1), "Дополнительное время");
        var updated = await (await api.SignIn("teacher").PostAsJsonAsync($"{path}/extensions", input)).ReadAsync<Cycle>();
        Assert.Equal(input.DueAt, updated.Deadlines.SubmissionDueAt);
        Assert.Equal(CycleState.Submission, updated.State);
        var after = await (await api.SignIn("mila").GetAsync(url)).ReadAsync<Entry>();
        Assert.Contains(AllowedAction.UploadFile, after.Summary.AllowedActions);
        await api.Client.HandInAsync(orbit);
        await api.SignIn("ivan").HandInAsync(vector);
        var teacher = api.SignIn("teacher");
        var open = $"{path}/open-review";
        var stale = await teacher.PostAsJsonAsync(open, new OpenReviewInput(cycle.Version));
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        var review = await (await teacher.PostAsJsonAsync(open, new OpenReviewInput(updated.Version))).ReadAsync<Cycle>();
        Assert.Equal(updated.Extensions, review.Extensions);
        var late = await teacher.PostAsJsonAsync($"{path}/extensions", input with { ExpectedVersion = updated.Version });
        Assert.Contains("VERSION_CONFLICT", await late.Content.ReadAsStringAsync());
        var second = new ExtendDeadlineInput(review.Version, now.AddHours(60), "Нужна повторная консультация");
        var extended = await (await teacher.PostAsJsonAsync($"{path}/extensions", second)).ReadAsync<Cycle>();
        Assert.Equal(2, extended.Extensions.Length);
        Assert.Equal(updated.Extensions[0], extended.Extensions[0]);
        Assert.Equal(review.Deadlines.ReviewDueAt, extended.Extensions[1].PreviousDueAt);
        var rework = await api.OpenReworkAsync(extended, extended.Entries.Single(e => e.Id == orbit.Id));
        Assert.Equal(extended.Extensions, rework.Extensions);
        var closed = await (await teacher.PostAsJsonAsync($"{path}/close", new CloseInput(rework.Version))).ReadAsync<Cycle>();
        Assert.Equal(extended.Extensions, closed.Extensions);
        Assert.DoesNotContain(AllowedAction.ExtendDeadline, closed.AllowedActions);
        var blocked = await teacher.PostAsJsonAsync($"{path}/extensions", input with { ExpectedVersion = closed.Version });
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
    }

    [Fact]
    public async Task ExtendingReworkDoesNotExtendPersonalTask()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var path = Workflow.Cycle(card.Cycle.Id);
        var remark = Remarks.Card(card.Remark.Id);
        var now = WholeSecond();
        await using var db = database.Open();
        await db.ReviewCycles.ExecuteUpdateAsync(s => s
            .SetProperty(c => c.SubmissionDueAt, now.AddDays(-3))
            .SetProperty(c => c.ReviewDueAt, now.AddDays(-2))
            .SetProperty(c => c.ReworkDueAt, now.AddHours(-1)));
        var due = now.AddHours(-2);
        await db.RemarkTasks.ExecuteUpdateAsync(s => s.SetProperty(t => t.DueAt, due));
        var expired = await (await api.SignIn("mila").GetAsync(remark)).ReadAsync<RemarkCard>();
        Assert.DoesNotContain(AllowedAction.ReassignTask, expired.AllowedActions);
        var input = new ExtendDeadlineInput(card.Cycle.Version, now.AddDays(1), "Новый срок доработки");
        var updated = await (await api.SignIn("teacher").PostAsJsonAsync($"{path}/extensions", input)).ReadAsync<Cycle>();
        Assert.Equal(CycleState.Rework, updated.State);
        Assert.Equal(input.DueAt, updated.Deadlines.ReworkDueAt);
        var current = await (await api.SignIn("oleg").GetAsync(remark)).ReadAsync<RemarkCard>();
        Assert.Equal(card.Version, current.Version);
        Assert.Equal(due, current.Task!.DueAt);
        Assert.True(current.Task.IsOverdue);
        Assert.DoesNotContain(AllowedAction.SubmitAttempt, current.AllowedActions);
        var refused = await api.Client.AttemptAsync(card.Remark.Id, Corrections.Input(card), Guid.NewGuid());
        Assert.Contains("DEADLINE_EXPIRED", await refused.Content.ReadAsStringAsync());
        var coordinator = api.SignIn("mila");
        var restored = await (await coordinator.GetAsync(remark)).ReadAsync<RemarkCard>();
        Assert.Contains(AllowedAction.ReassignTask, restored.AllowedActions);
        var assign = new ReassignInput(card.Version, "Согласовано", DueAt: input.DueAt);
        await (await coordinator.PostAsJsonAsync($"{remark}/reassign", assign)).ReadAsync<RemarkCard>();
    }

    [Fact]
    public async Task OnlyTeacherCanExtendActiveStageWithReasonAndOrderedFutureDeadline()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var teacher = api.SignIn("teacher");
        var draft = await teacher.AssignAsync(await teacher.CreateAsync(), database);
        var path = Workflow.Cycle(draft.Cycle.Id);
        var command = $"{path}/extensions";
        var next = draft.Deadlines.SubmissionDueAt.AddHours(1);
        var input = new ExtendDeadlineInput(draft.Cycle.Version, next, "Новый срок");
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsJsonAsync(command, input)).StatusCode);
        var start = await teacher.PostAsJsonAsync($"{path}/start", new StartInput(draft.Cycle.Version));
        var cycle = await start.ReadAsync<Cycle>();
        input = input with { ExpectedVersion = cycle.Version };
        foreach (var name in new[] { "mila", "oleg", "vera" })
            Assert.Equal(HttpStatusCode.Forbidden, (await api.SignIn(name).PostAsJsonAsync(command, input)).StatusCode);
        api.SignIn("teacher");
        foreach (var invalid in new[]
        {
            input with { Reason = "   " }, input with { Reason = new string('я', 2001) },
            input with { DueAt = cycle.Deadlines.SubmissionDueAt },
            input with { DueAt = cycle.Deadlines.SubmissionDueAt.AddMinutes(-1) },
            input with { DueAt = DateTimeOffset.UtcNow.AddMinutes(-1) },
            input with { DueAt = cycle.Deadlines.ReviewDueAt },
            input with { DueAt = cycle.Deadlines.ReviewDueAt.AddHours(1) }
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await teacher.PostAsJsonAsync(command, invalid)).StatusCode);
        var local = new { input.ExpectedVersion, dueAt = "2030-10-12T10:00:00", input.Reason };
        Assert.Equal(HttpStatusCode.BadRequest, (await teacher.PostAsJsonAsync(command, local)).StatusCode);
        var current = await (await teacher.GetAsync(path)).ReadAsync<Cycle>();
        Assert.Equal(cycle.Version, current.Version);
        Assert.Equal(cycle.Deadlines, current.Deadlines);
        Assert.Empty(current.Extensions);
        await using var db = database.Open();
        var now = WholeSecond();
        await db.ReviewCycles.ExecuteUpdateAsync(s => s
            .SetProperty(c => c.SubmissionDueAt, now.AddDays(-2))
            .SetProperty(c => c.ReviewDueAt, now.AddDays(-1)));
        var noRoom = await (await teacher.GetAsync(path)).ReadAsync<Cycle>();
        Assert.DoesNotContain(AllowedAction.ExtendDeadline, noRoom.AllowedActions);
        Assert.Equal(HttpStatusCode.BadRequest, (await teacher.PostAsJsonAsync(command, input)).StatusCode);
        await db.Courses.ExecuteUpdateAsync(s => s.SetProperty(c => c.ClosedAt, DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsJsonAsync(command, input)).StatusCode);
        Assert.False(await db.AuditLog.AnyAsync(a => a.Action == "extendDeadline"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CompetingExtensionOrTransitionCommitsOnlyOnce(bool transition)
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        foreach (var entry in cycle.Entries)
            await api.SignIn(entry.Team.Name == "Орбита" ? "mila" : "ivan").HandInAsync(entry);
        var teacher = api.SignIn("teacher");
        var path = Workflow.Cycle(cycle.Id);
        var command = $"{path}/extensions";
        var input = new ExtendDeadlineInput(cycle.Version, WholeSecond().AddHours(26), "Перенос");
        var responses = await Task.WhenAll(teacher.PostAsJsonAsync(command, input),
            transition ? teacher.PostAsJsonAsync($"{path}/open-review", new OpenReviewInput(cycle.Version))
                : teacher.PostAsJsonAsync(command, input with { DueAt = input.DueAt.AddHours(1) }));
        var winner = await Assert.Single(responses, r => r.IsSuccessStatusCode).ReadAsync<Cycle>();
        var stale = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        var saved = await (await teacher.GetAsync(path)).ReadAsync<Cycle>();
        Assert.Equal(cycle.Version + 1, saved.Version);
        Assert.Equal(winner.State, saved.State);
        Assert.Equal(winner.Deadlines, saved.Deadlines);
        Assert.Equal(winner.Extensions, saved.Extensions);
        Assert.Equal(saved.State == CycleState.Review ? 0 : 1, saved.Extensions.Length);
        await using var db = database.Open();
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "extendDeadline" || a.Action == "openReview"));
    }

    private static DateTimeOffset WholeSecond() =>
        DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
}
