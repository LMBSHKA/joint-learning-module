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

public class NotificationTests
{
    [Fact]
    public async Task SubmissionsAndCompletionsReachRecipientsOnlyWhenTheirEntryIsReadable()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var path = Workflow.Cycle(cycle.Id);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        var work = await api.SignIn("mila").HandInAsync(orbit);
        var file = Assert.Single(work.Versions);
        var own = await InboxAsync(api, "mila", path);
        Assert.Equal("start", Assert.Single(own.Items).Action);
        var member = Find(await InboxAsync(api, "oleg", path), "submitVersion");
        Assert.Equal(NotificationTarget.Entry, member.Target);
        Assert.Equal(orbit.Coordinator, member.Actor);
        Assert.Equal(file.Id, member.WorkVersionId);
        Assert.Equal(orbit.Team, member.Team);
        Assert.DoesNotContain((await InboxAsync(api, "vera", path)).Items, item => item.EntryId == orbit.Id);
        await api.SignIn("ivan").HandInAsync(vector);
        var teacher = await InboxAsync(api, "teacher", path);
        Assert.Equal(2, teacher.Items.Length);
        Assert.All(teacher.Items, item => Assert.Equal("submitVersion", item.Action));
        var opened = await (await api.Client.PostAsJsonAsync($"{path}/open-review", new OpenReviewInput(cycle.Version)))
            .ReadAsync<Cycle>();
        var reviewer = await InboxAsync(api, "vera", path);
        Assert.Contains(member, reviewer.Items);
        Assert.Equal(NotificationTarget.Cycle, Find(reviewer, "openReview").Target);
        var entry = opened.Entries.Single(e => e.Id == orbit.Id);
        await (await api.Client.PostAsJsonAsync(Remarks.Complete(orbit.Id), new CompleteReviewInput(entry.Version)))
            .ReadAsync<ReviewCard>();
        var completed = Find(await InboxAsync(api, "teacher", path), "completeReview");
        Assert.Equal(orbit.Reviewer, completed.Actor);
        Assert.Equal(file.Id, completed.WorkVersionId);
        Assert.Contains("без замечаний", completed.Message);
        Assert.Equal(completed, Find(await InboxAsync(api, "mila", path), "completeReview"));
        Assert.Equal(completed, Find(await InboxAsync(api, "oleg", path), "completeReview"));
        Assert.DoesNotContain((await InboxAsync(api, "vera", path)).Items, item => item.Action == "completeReview");
        Assert.DoesNotContain((await InboxAsync(api, "ivan", path)).Items, item => item.EntryId == orbit.Id);
    }

    [Fact]
    public async Task FormerReviewerLosesAllWorkLinksAndReplacementReasonRemainsPrivate()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var path = Workflow.Cycle(cycle.Id);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        var original = await InboxAsync(api, "vera", path);
        var submission = Assert.Single(original.Items, item => item.EntryId == orbit.Id);
        var change = new ReplacementInput(orbit.Version, AssignmentRole.Reviewer, vector.Coordinator.Id, "Личная причина");
        var command = $"{Submission.Card(orbit.Id)}/replacements";
        await (await api.SignIn("teacher").PostAsJsonAsync(command, change, Workflow.Json)).ReadAsync<Entry>();
        var previous = await InboxAsync(api, "vera", path);
        Assert.DoesNotContain(previous.Items, item => item.EntryId == orbit.Id);
        var json = await api.Client.GetStringAsync($"{path}/notifications");
        foreach (var id in new[] { orbit.Id, orbit.Team.Id, orbit.ReviewVersionId!.Value, submission.Id })
            Assert.DoesNotContain(id.ToString(), json);
        var current = await InboxAsync(api, "ivan", path);
        Assert.Contains(submission, current.Items);
        var assigned = Find(current, "replaceAssignment");
        Assert.Equal(orbit.Id, assigned.EntryId);
        Assert.Contains("рецензирование", assigned.Message);
        var raw = await api.Client.GetStringAsync($"{path}/notifications");
        foreach (var field in new[] { "reason", "changes", "previousUser", "artifactId", "subject", "objectKey" })
            Assert.DoesNotContain($"\"{field}\"", raw);
        Assert.DoesNotContain((await InboxAsync(api, "mila", path)).Items, item => item.Action == "replaceAssignment");
        await using var db = database.Open();
        await db.TeamMemberships.Where(m => m.UserId == vector.Coordinator.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.LeftAt, DateTimeOffset.UtcNow));
        var revoked = await api.SignIn("ivan").GetAsync($"{path}/notifications");
        Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);
        Assert.DoesNotContain(orbit.Id.ToString(), await revoked.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AssignmentCorrectionAndDecisionFollowTheActualTaskWithoutDuplicateRoles()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var path = Workflow.Cycle(card.Cycle.Id);
        var task = Find(await InboxAsync(api, "oleg", path), "acceptRemark");
        Assert.Equal(NotificationTarget.Remark, task.Target);
        Assert.Equal(card.Remark.Id, task.RemarkId);
        Assert.Equal(card.Task!.DueAt, task.DueAt);
        var first = await api.SubmitCorrectionAsync(card);
        foreach (var user in new[] { "vera", "mila", "teacher" })
        {
            var pending = Find(await InboxAsync(api, user, path), "submitAttempt");
            Assert.Equal(first.Id, pending.AttemptId);
            Assert.Equal(first.WorkVersionId, pending.WorkVersionId);
        }
        var sendBack = new ReturnAttemptInput(first.Version, "Укажите строку");
        var url = $"{Corrections.Attempt(first.RemarkId, first.Id)}/return";
        var returned = await (await api.SignIn("vera").PostAsJsonAsync(url, sendBack)).ReadAsync<RemarkCard>();
        var decision = Find(await InboxAsync(api, "oleg", path), "returnAttempt");
        Assert.Equal(first.Id, decision.AttemptId);
        var coordinator = api.SignIn("mila");
        var change = new ReassignInput(returned.Version, "Берусь за исправление", card.Entry.Coordinator.Id);
        var command = $"{Remarks.Card(first.RemarkId)}/reassign";
        var changed = await (await coordinator.PostAsJsonAsync(command, change)).ReadAsync<RemarkCard>();
        var former = await InboxAsync(api, "oleg", path);
        Assert.Contains(former.Items, item => item.Action == "publishRemark");
        Assert.DoesNotContain(former.Items, item => item.Action is "acceptRemark" or "returnAttempt" or "reassignTask");
        var combined = await InboxAsync(api, "mila", path);
        Assert.Equal(decision, Find(combined, "returnAttempt"));
        Assert.DoesNotContain(combined.Items, item => item.Actor?.Id == card.Entry.Coordinator.Id);
        var second = await (await coordinator.AttemptAsync(first.RemarkId, Corrections.Input(changed), Guid.NewGuid()))
            .ReadAsync<SubmittedAttempt>(HttpStatusCode.Created);
        var confirm = $"{Corrections.Attempt(first.RemarkId, second.Id)}/confirm";
        await (await api.SignIn("vera").PostAsJsonAsync(confirm, new ConfirmAttemptInput(second.Version)))
            .ReadAsync<RemarkCard>();
        var closed = await api.SignIn("teacher").PostAsJsonAsync($"{path}/close", new CloseInput(card.Cycle.Version));
        await closed.ReadAsync<Cycle>();
        var done = await InboxAsync(api, "mila", path);
        Assert.Equal(second.Id, Find(done, "confirmAttempt").AttemptId);
        Assert.Equal(NotificationTarget.Result, Find(done, "close").Target);
        Assert.DoesNotContain((await InboxAsync(api, "oleg", path)).Items, item => item.Action == "confirmAttempt");
    }

    [Fact]
    public async Task ReplacedCoordinatorKeepsOnlyMemberMessagesAndNewAssigneeReceivesTheirTask()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var path = Workflow.Cycle(card.Cycle.Id);
        var oleg = card.Task!.Assignee;
        var mila = card.Entry.Coordinator;
        var swap = new ReplacementInput(card.Entry.Version, AssignmentRole.Coordinator, oleg.Id, "Замена");
        var command = $"{Submission.Card(card.Entry.Id)}/replacements";
        await (await api.SignIn("teacher").PostAsJsonAsync(command, swap, Workflow.Json)).ReadAsync<Entry>();
        var coordinator = await InboxAsync(api, "oleg", path);
        Assert.Contains("координация", Find(coordinator, "replaceAssignment").Message);
        var change = new ReassignInput(card.Version, "Обновление срока", DueAt: card.Task.DueAt.AddHours(-1));
        var url = $"{Remarks.Card(card.Remark.Id)}/reassign";
        var updated = await (await api.Client.PostAsJsonAsync(url, change)).ReadAsync<RemarkCard>();
        await api.SubmitCorrectionAsync(updated);
        var former = await InboxAsync(api, "mila", path);
        Assert.Contains(former.Items, item => item.Action == "completeReview");
        Assert.DoesNotContain(former.Items, item => item.Action is "replaceAssignment" or "submitAttempt");
        var sendBack = Find(await InboxAsync(api, "vera", path), "submitAttempt");
        var pending = await (await api.Client.GetAsync(Remarks.Card(card.Remark.Id))).ReadAsync<RemarkCard>();
        var back = new ReturnAttemptInput(pending.Version, "Нужно уточнение");
        var returned = await (await api.Client.PostAsJsonAsync(
            $"{Corrections.Attempt(card.Remark.Id, sendBack.AttemptId!.Value)}/return", back)).ReadAsync<RemarkCard>();
        var transfer = new ReassignInput(returned.Version, "Смена исполнителя", mila.Id);
        await (await api.SignIn("oleg").PostAsJsonAsync(url, transfer)).ReadAsync<RemarkCard>();
        var assignment = Find(await InboxAsync(api, "mila", path), "reassignTask");
        Assert.Equal(oleg, assignment.Actor);
        Assert.Equal(card.Remark.Id, assignment.RemarkId);
    }

    [Fact]
    public async Task DisputeDeadlineAndCancellationStayOrderedAndReadOnly()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var disputed = await api.DisputeOrbitAsync(await api.PublishOrbitAsync(cycle));
        var path = Workflow.Cycle(cycle.Id);
        var teacher = await InboxAsync(api, "teacher", path);
        Assert.Equal(disputed.Remark.Id, Find(teacher, "disputeRemark").RemarkId);
        var decision = new ResolveInput(disputed.Version, DisputeDecision.Reject, "Замечание снято");
        var resolve = $"{Remarks.Card(disputed.Remark.Id)}/resolve";
        await (await api.Client.PostAsJsonAsync(resolve, decision, Workflow.Json)).ReadAsync<RemarkCard>();
        var extension = new ExtendDeadlineInput(cycle.Version, cycle.Deadlines.ReviewDueAt.AddHours(1), "Позже");
        var extended = await (await api.Client.PostAsJsonAsync($"{path}/extensions", extension)).ReadAsync<Cycle>();
        var cancel = new CancelInput(extended.Version, "Отмена");
        await (await api.Client.PostAsJsonAsync($"{path}/cancel", cancel)).ReadAsync<Cycle>();
        await using var db = database.Open();
        var instant = DateTimeOffset.UtcNow;
        await db.AuditLog.Where(a => a.Action == "cancel" || a.Action == "extendDeadline")
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.CreatedAt, instant));
        var count = await db.AuditLog.CountAsync();
        var inbox = await InboxAsync(api, "mila", path);
        Assert.Equal(CycleState.Cancelled, inbox.Cycle.State);
        Assert.Equal(inbox.Items.OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id), inbox.Items);
        Assert.Equal(inbox.Items.Length, inbox.Items.Select(i => i.Id).Distinct().Count());
        Assert.Equal(extended.Deadlines.ReviewDueAt, Find(inbox, "extendDeadline").DueAt);
        Assert.Equal(NotificationTarget.Result, Find(inbox, "cancel").Target);
        Assert.Contains("отклонено", Find(inbox, "resolveDispute").Message);
        Assert.Equal(inbox.Items, (await InboxAsync(api, "mila", path)).Items);
        Assert.Equal(count, await db.AuditLog.CountAsync());
        var expired = await api.SignIn("mila", expired: true).GetAsync($"{path}/notifications");
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }

    private static async Task<CycleNotifications> InboxAsync(ApiHost api, string user, string path) =>
        await (await api.SignIn(user).GetAsync($"{path}/notifications")).ReadAsync<CycleNotifications>();

    private static Notification Find(CycleNotifications inbox, string action) =>
        Assert.Single(inbox.Items, item => item.Action == action);
}
