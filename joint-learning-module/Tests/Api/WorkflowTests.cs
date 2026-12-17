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

public class WorkflowTests
{
    [Fact]
    public async Task FiveIndependentRolesResolveDisputeRetryOnV2AndKeepAllDecisionsAfterClosing()
    {
        await using var database = await TestDatabase.CreateAsync();
        await AddMemberAsync(database);
        await using var api = await ApiHost.StartAsync(database: database);
        using var teacher = api.CreateClient("teacher");
        using var coordinator = api.CreateClient("mila");
        using var member = api.CreateClient("nadya");
        using var reviewer = api.CreateClient("vera");
        using var assignee = api.CreateClient("oleg");
        using var partner = api.CreateClient("ivan");

        var started = await teacher.StartAsync(database);
        var path = Workflow.Cycle(started.Id);
        var orbit = started.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = started.Entries.Single(e => e.Team.Name == "Вектор");
        await partner.HandInAsync(vector);
        var review = await SubmitAndOpenAsync(teacher, coordinator, started, orbit);
        var original = review.Entries.Single(e => e.Id == orbit.Id);
        var publish = Remarks.Input(review, original);
        var key = Guid.NewGuid();
        using (var lost = await reviewer.PublishAsync(orbit.Id, publish, key))
            Assert.Equal(HttpStatusCode.Created, lost.StatusCode);
        var work = await (await member.GetAsync(Submission.Card(orbit.Id))).ReadAsync<Entry>();
        Assert.Equal([Role.Member], work.Summary.Roles);
        var remark = Assert.Single(work.Remarks);
        var card = Remarks.Card(remark.Id);
        var published = await (await reviewer.PublishAsync(orbit.Id, publish, key)).ReadAsync<RemarkCard>(HttpStatusCode.Created);
        Assert.Equal(remark.Id, published.Remark.Id);
        var objection = new DisputeInput(published.Version, "Расчёт приведён в приложении");
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsJsonAsync($"{card}/dispute", objection)).StatusCode);
        var disputed = await (await coordinator.PostAsJsonAsync($"{card}/dispute", objection)).ReadAsync<RemarkCard>();
        var decision = new ResolveInput(disputed.Version, DisputeDecision.Accept, "Покажите вывод в основной части",
            vector.Reviewer!.Id, review.Deadlines.ReworkDueAt);
        var accepted = await (await teacher.PostAsJsonAsync($"{card}/resolve", decision, Workflow.Json)).ReadAsync<RemarkCard>();
        Assert.Equal(vector.Reviewer, accepted.Task!.Assignee);
        var partnerEntry = review.Entries.Single(e => e.Id == vector.Id);
        await CompleteAsync(assignee, partnerEntry, noRemarks: true);
        await CompleteAsync(reviewer, accepted.Entry, noRemarks: false);
        var rework = await (await teacher.PostAsJsonAsync($"{path}/open-rework", new OpenReworkInput(review.Version)))
            .ReadAsync<Cycle>();
        var revised = await coordinator.HandInAsync(rework.Entries.Single(e => e.Id == orbit.Id));
        var assigned = await (await assignee.GetAsync(card)).ReadAsync<RemarkCard>();
        Assert.Contains(Role.Assignee, assigned.Entry.Roles);
        var input = Corrections.Input(assigned);
        Assert.Equal(revised.Versions[0].Id, input.WorkVersionId);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.AttemptAsync(remark.Id, input, Guid.NewGuid())).StatusCode);
        var attemptKey = Guid.NewGuid();
        using (var lost = await assignee.AttemptAsync(remark.Id, input, attemptKey))
            Assert.Equal(HttpStatusCode.Created, lost.StatusCode);
        var pending = await (await reviewer.GetAsync(card)).ReadAsync<RemarkCard>();
        var first = Assert.Single(pending.Attempts);
        var close = new CloseInput(rework.Version);
        var sendBack = new ReturnAttemptInput(pending.Version, "Укажите точную строку");
        var firstUrl = Corrections.Attempt(remark.Id, first.Id);
        var race = await Task.WhenAll(teacher.PostAsJsonAsync($"{path}/close", close),
            reviewer.PostAsJsonAsync($"{firstUrl}/return", sendBack));
        Assert.Equal(HttpStatusCode.Conflict, race[0].StatusCode);
        Assert.Contains("OPEN_REMARK", await race[0].Content.ReadAsStringAsync());
        var returned = await race[1].ReadAsync<RemarkCard>();
        var replay = await (await assignee.AttemptAsync(remark.Id, input, attemptKey))
            .ReadAsync<SubmittedAttempt>(HttpStatusCode.Created);
        Assert.Equal(first.Id, replay.Id);
        var updated = input with { ExpectedVersion = returned.Version, Location = "Страница 2, строка 18" };
        var second = await (await assignee.AttemptAsync(remark.Id, updated, Guid.NewGuid()))
            .ReadAsync<SubmittedAttempt>(HttpStatusCode.Created);
        var secondUrl = Corrections.Attempt(remark.Id, second.Id);
        var confirm = new ConfirmAttemptInput(second.Version);
        await (await reviewer.PostAsJsonAsync($"{secondUrl}/confirm", confirm)).ReadAsync<RemarkCard>();
        var closed = await (await teacher.PostAsJsonAsync($"{path}/close", close)).ReadAsync<Cycle>();
        Assert.Equal(CycleState.Completed, closed.State);
        Assert.Equal(new Counts(2, 2, 2, 1, 0, 1), closed.Counts);

        var history = await (await member.GetAsync(card)).ReadAsync<RemarkCard>();
        Assert.Equal(disputed.Dispute, history.Dispute);
        Assert.Equal(accepted.Resolution, history.Resolution);
        Assert.Equal(original.ReviewVersionId, history.ReviewVersionId);
        Assert.Equal([AttemptState.Returned, AttemptState.Confirmed], history.Attempts.Select(a => a.State));
        Assert.Equal(sendBack.Reason, history.Attempts[0].ReturnReason);
        Assert.All(history.Attempts, a =>
        {
            Assert.Equal(first.WorkVersionId, a.WorkVersionId);
            Assert.Equal(2, a.VersionNumber);
            Assert.Equal(accepted.Task.Assignee, a.Author);
            Assert.Equal(original.Reviewer, a.Reviewer);
        });
        var journal = await (await member.GetAsync($"{path}/history?remarkId={remark.Id}")).ReadAsync<CycleHistory>();
        Assert.Single(journal.Items, item => item.Action == "publishRemark");
        Assert.Equal(2, journal.Items.Count(item => item.Action == "submitAttempt"));
        Assert.Equal(first.Id, Assert.Single(journal.Items, item => item.Action == "returnAttempt").AttemptId);
        Assert.Equal(second.Id, Assert.Single(journal.Items, item => item.Action == "confirmAttempt").AttemptId);
        var queue = await (await member.GetAsync($"{path}/queue")).ReadAsync<CycleQueue>();
        Assert.Equal(history.Remark, Assert.Single(Assert.Single(queue.Entries).Remarks));
        var inbox = await (await assignee.GetAsync($"{path}/notifications")).ReadAsync<CycleNotifications>();
        Assert.Equal(second.Id, Assert.Single(inbox.Items, item => item.Action == "confirmAttempt").AttemptId);
        var result = await (await member.GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Equal(new Counts(1, 1, 1, 1, 0, 1), result.Counts);
        await using var db = database.Open();
        Assert.Equal(1, await db.Remarks.CountAsync());
        Assert.Equal(1, await db.RemarkTasks.CountAsync());
        Assert.Equal(2, await db.CorrectionAttempts.CountAsync());
        Assert.Equal(3, await db.WorkVersions.CountAsync());
    }

    [Fact]
    public async Task ExceptionalClosureRacingClarificationNeverDropsAChangeOrDuplicatesAnException()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var card = await api.PublishOrbitAsync(cycle);
        var rework = await api.OpenReworkAsync(cycle, card.Entry);
        using var teacher = api.CreateClient("teacher");
        using var reviewer = api.CreateClient("vera");
        using var author = api.CreateClient("mila");
        var path = Workflow.Cycle(cycle.Id);
        var command = $"{path}/close-with-exceptions";
        var remark = Remarks.Card(card.Remark.Id);
        var reason = new RemarkExceptionInput(card.Remark.Id, card.Version, "Команда не успела ответить");
        var input = new CloseWithExceptionsInput(rework.Version, [reason]);
        var clarification = new ClarificationInput(card.Version, "Речь о втором разделе");
        var responses = await Task.WhenAll(teacher.PostAsJsonAsync(command, input),
            reviewer.PostAsJsonAsync($"{remark}/clarifications", clarification));
        var conflict = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Contains("VERSION_CONFLICT", await conflict.Content.ReadAsStringAsync());
        var changed = responses[1].IsSuccessStatusCode;
        if (changed)
        {
            var preview = await (await teacher.GetAsync($"{path}/readiness?action=closeWithExceptions")).ReadAsync<Readiness>();
            var current = Assert.Single(preview.OpenRemarks);
            Assert.Equal(card.Version + 1, current.Version);
            var retry = input with { Exceptions = [reason with { ExpectedVersion = current.Version }] };
            await (await teacher.PostAsJsonAsync(command, retry)).ReadAsync<Cycle>();
        }
        else
            await responses[0].ReadAsync<Cycle>();
        var result = await (await author.GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Equal(CycleState.CompletedWithExceptions, result.Cycle.State);
        Assert.Equal(reason.Reason, Assert.Single(result.Exceptions).Reason);
        var saved = await (await author.GetAsync(remark)).ReadAsync<RemarkCard>();
        Assert.Equal(RemarkState.Excluded, saved.Remark.State);
        Assert.Equal(changed ? 1 : 0, saved.Clarifications.Length);
        var events = await (await teacher.GetAsync($"{path}/history")).ReadAsync<CycleHistory>();
        Assert.Equal(changed ? 1 : 0, events.Items.Count(e => e.Action == "clarifyRemark"));
        Assert.Single(events.Items, e => e.Action == "excludeRemark");
        Assert.Single(events.Items, e => e.Action == "closeWithExceptions");
    }

    [Fact]
    public async Task CancellationCannotOverwriteOrInventAnExplicitReviewCompletion()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        using var teacher = api.CreateClient("teacher");
        using var reviewer = api.CreateClient("vera");
        using var author = api.CreateClient("mila");
        var path = Workflow.Cycle(cycle.Id);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var cancel = new CancelInput(cycle.Version, "Отмена занятия");
        var complete = new CompleteReviewInput(orbit.Version, true);
        var responses = await Task.WhenAll(teacher.PostAsJsonAsync($"{path}/cancel", cancel),
            reviewer.PostAsJsonAsync(Remarks.Complete(orbit.Id), complete));
        var cancelled = await responses[0].ReadAsync<Cycle>();
        Assert.True(responses[1].StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict);
        var completed = responses[1].IsSuccessStatusCode;
        var result = await (await author.GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Equal(CycleState.Cancelled, result.Cycle.State);
        Assert.Equal(cancel.Reason, result.CancellationReason);
        Assert.Equal(completed ? 1 : 0, cancelled.Counts.ReviewsCompleted);
        Assert.Equal(cancelled.Counts.ReviewsCompleted, result.Counts.ReviewsCompleted);
        var entry = Assert.Single(result.Entries);
        Assert.Equal(completed ? ReviewState.CompletedWithoutRemarks : ReviewState.Cancelled, entry.ReviewState);
        Assert.Equal(completed ? orbit.Reviewer : null, entry.ReviewCompletedBy);
        var later = await reviewer.PostAsJsonAsync(Remarks.Complete(orbit.Id), new CompleteReviewInput(entry.Version));
        Assert.Equal(HttpStatusCode.Conflict, later.StatusCode);
        await using var db = database.Open();
        Assert.Equal(completed ? 1 : 0, await db.ReviewCompletions.CountAsync());
        Assert.Equal(completed ? 1 : 0, await db.AuditLog.CountAsync(a => a.Action == "completeReview"));
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "cancel"));
    }

    private static async Task<Cycle> SubmitAndOpenAsync(HttpClient teacher, HttpClient coordinator, Cycle cycle,
        EntrySummary entry)
    {
        var pdf = await coordinator.UploadAsync(entry.Id);
        Assert.Equal(ArtifactState.Ready, (await coordinator.CheckAsync(pdf.Id)).State);
        var key = Guid.NewGuid();
        var input = new OpenReviewInput(cycle.Version);
        var url = $"{Workflow.Cycle(cycle.Id)}/open-review";
        var responses = await Task.WhenAll(coordinator.SubmitAsync(entry, pdf.Id, key),
            teacher.PostAsJsonAsync(url, input));
        var submitted = await responses[0].ReadAsync<Entry>(HttpStatusCode.Created);
        var open = responses[1];
        if (open.StatusCode == HttpStatusCode.Conflict)
        {
            Assert.Contains("MISSING_WORK", await open.Content.ReadAsStringAsync());
            open = await teacher.PostAsJsonAsync(url, input);
        }
        var review = await open.ReadAsync<Cycle>();
        var replay = await (await coordinator.SubmitAsync(entry, pdf.Id, key)).ReadAsync<Entry>(HttpStatusCode.Created);
        var original = Assert.Single(submitted.Versions).Id;
        Assert.Equal(original, Assert.Single(replay.Versions).Id);
        Assert.Equal(original, review.Entries.Single(e => e.Id == entry.Id).ReviewVersionId);
        return review;
    }

    private static async Task CompleteAsync(HttpClient client, EntrySummary entry, bool noRemarks)
    {
        var input = new CompleteReviewInput(entry.Version, noRemarks);
        var response = await client.PostAsJsonAsync(Remarks.Complete(entry.Id), input);
        Assert.Equal(noRemarks, (await response.ReadAsync<ReviewCard>()).NoRemarks);
    }

    private static async Task AddMemberAsync(TestDatabase database)
    {
        await using var db = database.Open();
        var team = await db.Teams.SingleAsync(t => t.Name == "Орбита");
        var now = DateTimeOffset.UtcNow;
        var user = new User { Subject = "demo:nadya", DisplayName = "Надежда Власова", CreatedAt = now };
        db.CourseMemberships.Add(new CourseMembership
        {
            User = user, CourseId = team.CourseId, Role = CourseRole.Student, CreatedAt = now
        });
        db.TeamMemberships.Add(new TeamMembership { User = user, TeamId = team.Id, JoinedAt = now });
        await db.SaveChangesAsync();
    }
}
