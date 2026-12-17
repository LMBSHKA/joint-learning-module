using System.Net;
using System.Net.Http.Json;
using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.DTO.Remarks;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Models.Entities;
using Models.Enums;
using Tests.Support;
using ReviewCard = Application.DTO.Entries.Review;

namespace Tests.Api;

public class HistoryTests
{
    [Fact]
    public async Task HistoryPreservesOriginalActorsClarificationsAssignmentsAndDecisions()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var card = await api.PublishOrbitAsync(cycle);
        var url = Remarks.Card(card.Remark.Id);
        var input = new ClarificationInput(card.Version, "См. таблицу 2");
        var clarified = await (await api.Client.PostAsJsonAsync($"{url}/clarifications", input)).ReadAsync<RemarkCard>();
        var disputed = await api.DisputeOrbitAsync(clarified);
        var teacher = api.SignIn("teacher");
        var options = await (await teacher.GetAsync($"{url}/assignees")).ReadAsync<AssigneeOptions>();
        var mila = card.Entry.Coordinator;
        var oleg = options.Assignees.Single(u => u.Id != mila.Id);
        var decision = new ResolveInput(disputed.Version, DisputeDecision.Accept, "Добавьте пояснение",
            mila.Id, options.ReworkDueAt.AddHours(-2));
        var resolved = await (await teacher.PostAsJsonAsync($"{url}/resolve", decision, Workflow.Json)).ReadAsync<RemarkCard>();
        var rework = await api.OpenReworkAsync(cycle, resolved.Entry);
        var coordinator = api.SignIn("mila");
        var change = new ReassignInput(resolved.Version, "Олег подготовит пояснение", oleg.Id, options.ReworkDueAt);
        await (await coordinator.PostAsJsonAsync($"{url}/reassign", change)).ReadAsync<RemarkCard>();
        var revised = await coordinator.HandInAsync(rework.Entries.Single(e => e.Id == card.Entry.Id));
        var assigned = await (await api.SignIn("oleg").GetAsync(url)).ReadAsync<RemarkCard>();
        var attempt = await api.SubmitCorrectionAsync(assigned);
        var command = $"{Corrections.Attempt(card.Remark.Id, attempt.Id)}/confirm";
        await (await api.SignIn("vera").PostAsJsonAsync(command, new ConfirmAttemptInput(attempt.Version)))
            .ReadAsync<RemarkCard>();
        var path = Workflow.Cycle(cycle.Id);
        await (await api.SignIn("teacher").PostAsJsonAsync($"{path}/close", new CloseInput(rework.Version)))
            .ReadAsync<Cycle>();

        var journal = await HistoryAsync(teacher, $"{path}/history");
        Assert.Equal(CycleState.Completed, journal.Cycle.State);
        Assert.Equal(3, journal.Items.Count(i => i.Action == "submitVersion"));
        Assert.Contains(journal.Items, i => i.Action == "completeReview" && i.NoRemarks == true);
        var work = await HistoryAsync(api.SignIn("mila"), $"{path}/history?entryId={card.Entry.Id}");
        Assert.All(work.Items, i => Assert.Equal(card.Entry.Id, i.EntryId));
        Assert.Equal([1, 2], work.Items.Where(i => i.Action == "submitVersion").Select(i => i.VersionNumber!.Value));
        Assert.False(Find(work, "completeReview").NoRemarks);
        var history = await HistoryAsync(api.Client, $"{path}/history?remarkId={card.Remark.Id}");
        Assert.Equal(work.Items.Where(i => i.RemarkId == card.Remark.Id), history.Items);
        Assert.All(history.Items, item =>
        {
            Assert.Equal(1, item.RemarkNumber);
            Assert.Equal(card.Entry.Team, item.Team);
            Assert.Equal(card.Entry.Id, item.EntryId);
        });
        var published = Find(history, "publishRemark");
        Assert.Equal(card.Author, published.Actor);
        Assert.Equal(card.ReviewVersionId, published.WorkVersionId);
        Assert.Equal(card.Remark.Problem, published.Text);
        Assert.Equal(input.Text, Find(history, "clarifyRemark").Text);
        Assert.Equal(disputed.Dispute!.Reason, Find(history, "disputeRemark").Reason);
        var acceptance = Find(history, "resolveDispute");
        Assert.Equal(resolved.Resolution!.Teacher, acceptance.Actor);
        Assert.Equal(decision.Decision, acceptance.Decision);
        Assert.Equal(decision.Reason, acceptance.Reason);
        Assert.Equal(mila, acceptance.CurrentUser);
        var reassigned = Find(history, "reassignTask");
        Assert.Equal(mila, reassigned.Actor);
        Assert.Equal(mila, reassigned.PreviousUser);
        Assert.Equal(oleg, reassigned.CurrentUser);
        Assert.Equal(decision.DueAt, reassigned.PreviousDueAt);
        Assert.Equal(change.DueAt, reassigned.DueAt);
        Assert.Equal(change.Reason, reassigned.Reason);
        Assert.Equal(oleg, Find(history, "submitAttempt").Actor);
        var confirmed = Find(history, "confirmAttempt");
        Assert.Equal(card.Author, confirmed.Actor);
        Assert.Equal("inReview", confirmed.FromState);
        Assert.Equal("confirmed", confirmed.ToState);
        Assert.Equal(attempt.Id, confirmed.AttemptId);
        Assert.Equal(revised.Versions[0].Id, confirmed.WorkVersionId);
        Assert.Equal(2, confirmed.VersionNumber);
    }

    [Fact]
    public async Task CycleEventsDoNotExposeOtherTeamsExceptionsOrInternalData()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var card = await api.PublishOrbitAsync(cycle);
        var orbit = card.Entry;
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        await (await api.Client.PostAsJsonAsync(Remarks.Complete(orbit.Id), new CompleteReviewInput(orbit.Version)))
            .ReadAsync<ReviewCard>();
        var teacher = api.SignIn("teacher");
        var path = Workflow.Cycle(cycle.Id);
        var skip = new AddExceptionInput(cycle.Version, IssueTarget.Review, vector.Id, "Отсутствовал на занятии");
        var ready = await (await teacher.PostAsJsonAsync($"{path}/exceptions", skip, Workflow.Json)).ReadAsync<Readiness>();
        var rework = await (await teacher.PostAsJsonAsync($"{path}/open-rework", new OpenReworkInput(ready.Cycle.Version)))
            .ReadAsync<Cycle>();
        var extend = new ExtendDeadlineInput(rework.Version, rework.Deadlines.ReworkDueAt.AddDays(1), "Личное основание");
        var extended = await (await teacher.PostAsJsonAsync($"{path}/extensions", extend)).ReadAsync<Cycle>();
        var reason = "Замечание не рассмотрено";
        var close = new CloseWithExceptionsInput(extended.Version, [new RemarkExceptionInput(card.Remark.Id, card.Version, reason)]);
        await (await teacher.PostAsJsonAsync($"{path}/close-with-exceptions", close)).ReadAsync<Cycle>();
        var url = $"{path}/history";
        var all = await HistoryAsync(teacher, url);
        Assert.Equal(extend.Reason, Find(all, "extendDeadline").Reason);
        Assert.Equal(reason, Find(all, "excludeRemark").Reason);
        Assert.Equal(vector.Id, Find(all, "addException").EntryId);
        Assert.Equal(IssueTarget.Review, Find(all, "addException").ExceptionTarget);
        Assert.Contains(all.Items, i => i.Action == "editEntries");
        var filtered = await HistoryAsync(teacher, $"{url}?entryId={vector.Id}");
        Assert.Equal(skip.Reason, Find(filtered, "addException").Reason);
        Assert.DoesNotContain(filtered.Items, i => i.RemarkId.HasValue);
        Assert.DoesNotContain(all.Items, i => i.Action == "uploadFile");
        var json = await teacher.GetStringAsync(url);
        foreach (var field in new[] { "changes", "artifactId", "subject", "objectKey", "sha256", "excludedRemarks",
            "idempotencyKey", "reviewerAssignmentId", "expectedVersion", "exceptionId", "actorId" })
            Assert.DoesNotContain($"\"{field}\"", json);
        var own = await HistoryAsync(api.SignIn("mila"), url);
        Assert.Null(Find(own, "extendDeadline").Reason);
        Assert.Equal(extended.Deadlines.ReworkDueAt, Find(own, "extendDeadline").DueAt);
        Assert.Equal(reason, Find(own, "excludeRemark").Reason);
        Assert.DoesNotContain(own.Items, i => i.Action is "editEntries" or "addException");
        var mila = await api.Client.GetStringAsync(url);
        Assert.DoesNotContain(vector.Id.ToString(), mila);
        Assert.DoesNotContain(vector.Team.Id.ToString(), mila);
        Assert.DoesNotContain(vector.ReviewVersionId!.Value.ToString(), mila);
        var ivan = await api.SignIn("ivan").GetStringAsync(url);
        Assert.DoesNotContain(card.Remark.Id.ToString(), ivan);
        Assert.DoesNotContain(orbit.Id.ToString(), ivan);
        Assert.DoesNotContain(orbit.ReviewVersionId!.Value.ToString(), ivan);
        Assert.Equal(skip.Reason, Find(await HistoryAsync(api.Client, url), "addException").Reason);
    }

    [Fact]
    public async Task FiltersCheckBothObjectLinksAndCurrentRightsAfterReplacement()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var card = await api.PublishOrbitAsync(cycle);
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        var url = $"{Workflow.Cycle(cycle.Id)}/history";
        var entry = $"{url}?entryId={card.Entry.Id}";
        var remark = $"{url}?remarkId={card.Remark.Id}";
        var both = $"{entry}&remarkId={card.Remark.Id}";
        Assert.Equal(card.Remark.Id, Assert.Single((await HistoryAsync(api.Client, both)).Items).RemarkId);
        var teacher = api.SignIn("teacher");
        var mismatch = $"{remark}&entryId={vector.Id}";
        foreach (var unavailable in new[] { mismatch, $"{url}?entryId={Guid.NewGuid()}", $"{url}?remarkId={Guid.NewGuid()}" })
            Assert.Equal(HttpStatusCode.NotFound, (await teacher.GetAsync(unavailable)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await teacher.GetAsync($"{url}?entryId=invalid")).StatusCode);
        var input = new ReplacementInput(card.Entry.Version, AssignmentRole.Reviewer, vector.Coordinator.Id, "По заявлению");
        await (await teacher.PostAsJsonAsync($"{Submission.Card(card.Entry.Id)}/replacements", input, Workflow.Json))
            .ReadAsync<Entry>();
        var change = Find(await HistoryAsync(teacher, entry), "replaceAssignment");
        Assert.Equal(input.Reason, change.Reason);
        Assert.Equal(card.Author, change.PreviousUser);
        Assert.Equal(vector.Coordinator, change.CurrentUser);
        var previous = api.SignIn("vera");
        foreach (var unavailable in new[] { entry, remark, both })
            Assert.Equal(HttpStatusCode.NotFound, (await previous.GetAsync(unavailable)).StatusCode);
        Assert.DoesNotContain((await HistoryAsync(previous, url)).Items, item => item.EntryId == card.Entry.Id);
        var current = api.SignIn("ivan");
        var assigned = Find(await HistoryAsync(current, entry), "replaceAssignment");
        Assert.Equal(change.Id, assigned.Id);
        Assert.Null(assigned.PreviousUser);
        Assert.Null(assigned.Reason);
        Assert.Equal(card.Author, Find(await HistoryAsync(current, remark), "publishRemark").Actor);
        await using var db = database.Open();
        await db.TeamMemberships.Where(m => m.UserId == vector.Coordinator.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.LeftAt, DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.NotFound, (await current.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task EventsAtTheSameTimeUseIdsAndUnknownOrUnsubmittedEventsStayHidden()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var url = $"{Workflow.Cycle(cycle.Id)}/history";
        await api.SignIn("mila").UploadAsync(orbit.Id);
        Assert.Empty((await HistoryAsync(api.Client, $"{url}?entryId={orbit.Id}")).Items);
        Assert.Equal(HttpStatusCode.NotFound, (await api.SignIn("vera").GetAsync($"{url}?entryId={orbit.Id}")).StatusCode);
        await using var db = database.Open();
        var instant = DateTimeOffset.UtcNow.AddMinutes(1);
        var draft = await db.AuditLog.SingleAsync(a => a.Action == "createCycle");
        AuditEntry Event(int id, string action) => new()
        {
            Id = Guid.Parse($"00000000-0000-4000-8000-{id:D12}"), EntityType = "cycle", EntityId = cycle.Id,
            CourseId = draft.CourseId, ActorId = draft.ActorId, Action = action, CreatedAt = instant,
            Changes = """{"privateData":"hidden"}"""
        };
        var first = Event(1, "editSettings");
        var last = Event(3, "editEntries");
        db.AuditLog.AddRange(last, Event(2, "internalEvent"), first);
        await db.SaveChangesAsync();
        var before = await db.AuditLog.CountAsync();
        var teacher = api.SignIn("teacher");
        var history = await HistoryAsync(teacher, url);
        Assert.Equal([first.Id, last.Id], history.Items.TakeLast(2).Select(i => i.Id));
        Assert.DoesNotContain(history.Items, item => item.Action is "internalEvent" or "uploadFile");
        Assert.Equal(history.Items, (await HistoryAsync(teacher, url)).Items);
        Assert.DoesNotContain("privateData", await teacher.GetStringAsync(url));
        Assert.Equal(before, await db.AuditLog.CountAsync());
    }

    private static HistoryItem Find(CycleHistory history, string action) =>
        Assert.Single(history.Items, item => item.Action == action);

    private static async Task<CycleHistory> HistoryAsync(HttpClient client, string path) =>
        await (await client.GetAsync(path)).ReadAsync<CycleHistory>();
}
