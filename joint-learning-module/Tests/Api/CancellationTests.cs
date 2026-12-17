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

public class CancellationTests
{
    [Fact]
    public async Task CancellationRequiresTeacherActiveCycleReasonAndCurrentVersion()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var teacher = api.SignIn("teacher");
        var draft = await teacher.AssignAsync(await teacher.CreateAsync(), database);
        var path = Workflow.Cycle(draft.Cycle.Id);
        var command = $"{path}/cancel";
        var initial = new CancelInput(draft.Cycle.Version, "Задание снято с курса");
        Assert.DoesNotContain(AllowedAction.Cancel, draft.AllowedActions);
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsJsonAsync(command, initial)).StatusCode);
        var cycle = await (await teacher.PostAsJsonAsync($"{path}/start", new StartInput(draft.Cycle.Version)))
            .ReadAsync<Cycle>();
        Assert.Contains(AllowedAction.Cancel, cycle.AllowedActions);
        var input = initial with { ExpectedVersion = cycle.Version };
        var student = api.SignIn("mila");
        var own = await (await student.GetAsync(path)).ReadAsync<Cycle>();
        Assert.DoesNotContain(AllowedAction.Cancel, own.AllowedActions);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.PostAsJsonAsync(command, input)).StatusCode);
        api.SignIn("teacher");
        var stale = await teacher.PostAsJsonAsync(command, initial);
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        foreach (var reason in new[] { "    ", new string('я', 2001) })
        {
            var bad = await teacher.PostAsJsonAsync(command, input with { Reason = reason });
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
            Assert.Contains("reason", await bad.Content.ReadAsStringAsync());
        }
        await using var db = database.Open();
        Assert.False(await db.AuditLog.AnyAsync(a => a.Action == "cancel"));
        var past = DateTimeOffset.UtcNow.AddMinutes(-1);
        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.SubmissionDueAt, past));
        var expired = await (await teacher.GetAsync(path)).ReadAsync<Cycle>();
        Assert.Contains(AllowedAction.Cancel, expired.AllowedActions);
        var cancelled = await (await teacher.PostAsJsonAsync(command, input)).ReadAsync<Cycle>();
        Assert.Equal(CycleState.Cancelled, cancelled.State);
        Assert.Equal(new Counts(2), cancelled.Counts);
        Assert.Null(cancelled.NextDueAt);
        var result = await (await teacher.GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Equal(input.Reason, result.CancellationReason);
        Assert.NotNull(result.ClosedAt);
        Assert.Empty(result.Exceptions);
    }

    [Fact]
    public async Task CancellationOnSubmissionKeepsUnpinnedPdfPrivateAndStopsInspectionAndSubmission()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var path = Workflow.Cycle(cycle.Id);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        var work = await api.SignIn("mila").HandInAsync(orbit);
        var pdf = Submission.FileUrl(Assert.Single(work.Versions).Id);
        var upload = await api.SignIn("ivan").UploadAsync(vector.Id);
        var input = new CancelInput(cycle.Version, "Смена программы");
        var cancelled = await (await api.SignIn("teacher").PostAsJsonAsync($"{path}/cancel", input)).ReadAsync<Cycle>();
        Assert.Equal(new Counts(2, 1), cancelled.Counts);
        Assert.All(cancelled.Entries, e => Assert.Equal(ReviewState.NotStarted, e.ReviewState));
        var reviewer = api.SignIn("vera");
        var result = await (await reviewer.GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Equal(vector.Id, Assert.Single(result.Entries).Id);
        Assert.Equal(new Counts(1), result.Counts);
        foreach (var url in new[] { Submission.Card(orbit.Id), $"{Submission.Card(orbit.Id)}/review", pdf })
            Assert.Equal(HttpStatusCode.NotFound, (await reviewer.GetAsync(url)).StatusCode);
        Assert.Equal(Submission.Pdf, await api.SignIn("mila").GetByteArrayAsync(pdf));
        var coordinator = api.SignIn("ivan");
        Assert.Equal(ArtifactState.Checking, (await coordinator.CheckAsync(upload.Id)).State);
        var refused = await coordinator.SubmitAsync(vector, upload.Id, Guid.NewGuid());
        Assert.Contains("TRANSITION_BLOCKED", await refused.Content.ReadAsStringAsync());
        await using var db = database.Open();
        Assert.Equal(1, await db.WorkVersions.CountAsync());
        Assert.Equal(ArtifactState.Checking, (await db.Artifacts.SingleAsync(a => a.Id == upload.Id)).State);
    }

    [Fact]
    public async Task ConcurrentCancellationKeepsOldExceptionAndExcludesOpenRemarksOnlyOnce()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var first = await api.PublishOrbitAsync(cycle);
        var another = Remarks.Input(cycle, first.Entry) with { Problem = "Нет источника" };
        var second = await (await api.Client.PublishAsync(first.Entry.Id, another, Guid.NewGuid()))
            .ReadAsync<RemarkCard>(HttpStatusCode.Created);
        var accepted = await api.AcceptOrbitAsync(first);
        var disputed = await api.DisputeOrbitAsync(second);
        var teacher = api.SignIn("teacher");
        var path = Workflow.Cycle(cycle.Id);
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        var skip = new AddExceptionInput(cycle.Version, IssueTarget.Review, vector.Id, "Рецензент выбыл");
        var ready = await (await teacher.PostAsJsonAsync($"{path}/exceptions", skip, Workflow.Json)).ReadAsync<Readiness>();
        var input = new CancelInput(ready.Cycle.Version, "  Задание отозвано  ");
        var command = $"{path}/cancel";
        var responses = await Task.WhenAll(teacher.PostAsJsonAsync(command, input), teacher.PostAsJsonAsync(command, input));
        var cancelled = await Assert.Single(responses, r => r.IsSuccessStatusCode).ReadAsync<Cycle>();
        var stale = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        var repeat = await teacher.PostAsJsonAsync(command, new CancelInput(cancelled.Version, "Иная причина"));
        Assert.Contains("TRANSITION_BLOCKED", await repeat.Content.ReadAsStringAsync());
        Assert.Equal(input.ExpectedVersion + 1, cancelled.Version);
        Assert.Equal([AllowedAction.ViewResult], cancelled.AllowedActions);
        Assert.Equal(new Counts(2, 2, 0, 2, Exceptions: 3), cancelled.Counts);
        Assert.Equal(ReviewState.Cancelled, cancelled.Entries.Single(e => e.Id == first.Entry.Id).ReviewState);
        Assert.Equal(ReviewState.Excluded, cancelled.Entries.Single(e => e.Id == vector.Id).ReviewState);
        var result = await (await teacher.GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Equal(CycleState.Cancelled, result.Cycle.State);
        Assert.Equal(cancelled.Counts, result.Counts);
        Assert.Empty(result.AllowedActions);
        Assert.Equal(input.Reason.Trim(), result.CancellationReason);
        Assert.Contains(Assert.Single(ready.Exceptions), result.Exceptions);
        var added = result.Exceptions.Where(e => e.TargetType == IssueTarget.Remark).ToArray();
        Assert.Equal(2, added.Length);
        Assert.All(added, e =>
        {
            Assert.Equal(result.CancellationReason, e.Reason);
            Assert.Equal(result.ClosedAt, e.CreatedAt);
        });
        var assignee = api.SignIn("oleg");
        var task = await (await assignee.GetAsync(Remarks.Card(first.Remark.Id))).ReadAsync<RemarkCard>();
        Assert.Equal(accepted.Task!.Id, task.Task!.Id);
        Assert.False(task.Task.IsActive);
        Assert.Equal(RemarkState.Excluded, task.Remark.State);
        Assert.DoesNotContain(Role.Assignee, task.Entry.Roles);
        Assert.Empty(task.AllowedActions);
        var reviewer = api.SignIn("vera");
        var dispute = await (await reviewer.GetAsync(Remarks.Card(second.Remark.Id))).ReadAsync<RemarkCard>();
        Assert.Equal(disputed.Dispute, dispute.Dispute);
        Assert.Equal(disputed.Author, dispute.Author);
        Assert.Equal(RemarkState.Excluded, dispute.Remark.State);
        var review = await (await reviewer.GetAsync($"{Submission.Card(first.Entry.Id)}/review")).ReadAsync<ReviewCard>();
        Assert.Null(review.CompletedAt);
        Assert.Null(review.NoRemarks);
        Assert.DoesNotContain(AllowedAction.PublishRemark, review.Entry.AllowedActions);
        Assert.DoesNotContain(AllowedAction.CompleteReview, review.Entry.AllowedActions);
        var publish = await reviewer.PublishAsync(first.Entry.Id, Remarks.Input(cycle, review.Entry), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, publish.StatusCode);
        var late = await reviewer.PostAsJsonAsync(Remarks.Complete(first.Entry.Id), new CompleteReviewInput(review.Entry.Version));
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        var own = await (await api.SignIn("ivan").GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Equal(skip.Reason, Assert.Single(own.Exceptions).Reason);
        Assert.Equal(new Counts(1, 1, Exceptions: 1), own.Counts);
        await using var db = database.Open();
        Assert.Equal(2, await db.AuditLog.CountAsync(a => a.Action == "excludeRemark"));
        var audit = await db.AuditLog.SingleAsync(a => a.Action == "cancel");
        Assert.Equal("review", audit.FromState);
        Assert.Equal("cancelled", audit.ToState);
        Assert.Equal(result.CancellationReason, audit.Reason);
        Assert.Equal(cycle.Id, audit.EntityId);
        Assert.Equal(3, await db.ReviewExceptions.CountAsync());
        Assert.False(await db.ReviewCompletions.AnyAsync());
    }

    [Fact]
    public async Task CancellationOnReworkKeepsConfirmedAttemptAndBothVersionsWithTheirAuthors()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var attempt = await api.SubmitCorrectionAsync(card);
        var command = $"{Corrections.Attempt(attempt.RemarkId, attempt.Id)}/confirm";
        var reviewer = api.SignIn("vera");
        var confirmed = await (await reviewer.PostAsJsonAsync(command, new ConfirmAttemptInput(attempt.Version)))
            .ReadAsync<RemarkCard>();
        var work = Submission.Card(card.Entry.Id);
        var original = await (await reviewer.GetAsync(work)).ReadAsync<Entry>();
        var teacher = api.SignIn("teacher");
        var path = Workflow.Cycle(card.Cycle.Id);
        var input = new CancelInput(card.Cycle.Version, "Курс перенесён");
        var cancelled = await (await teacher.PostAsJsonAsync($"{path}/cancel", input)).ReadAsync<Cycle>();
        Assert.Equal(CycleState.Cancelled, cancelled.State);
        Assert.Equal(new Counts(2, 2, 2, 1, 0, 1), cancelled.Counts);
        var close = await teacher.PostAsJsonAsync($"{path}/close", new CloseInput(cancelled.Version));
        Assert.Equal(HttpStatusCode.Conflict, close.StatusCode);
        var extend = new ExtendDeadlineInput(cancelled.Version, cancelled.Deadlines.ReworkDueAt.AddDays(1), "Позже");
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsJsonAsync($"{path}/extensions", extend)).StatusCode);
        api.SignIn("vera");
        var result = await (await reviewer.GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Equal(input.Reason, result.CancellationReason);
        Assert.Empty(result.Exceptions);
        var saved = await (await reviewer.GetAsync(Remarks.Card(card.Remark.Id))).ReadAsync<RemarkCard>();
        Assert.Equal(confirmed.Author, saved.Author);
        Assert.Equal(confirmed.Attempts, saved.Attempts);
        Assert.Equal(confirmed.Remark, saved.Remark);
        Assert.Equal(confirmed.Version, saved.Version);
        Assert.Empty(saved.AllowedActions);
        var history = await (await reviewer.GetAsync(work)).ReadAsync<Entry>();
        Assert.Equal(original.Versions, history.Versions);
        Assert.Equal(original.Summary.ReviewCompletedBy, history.Summary.ReviewCompletedBy);
        Assert.Equal(2, history.Versions.Length);
        foreach (var version in history.Versions)
            Assert.Equal(Submission.Pdf, await reviewer.GetByteArrayAsync(Submission.FileUrl(version.Id)));
    }

    [Fact]
    public async Task ConcurrentCancellationAndExceptionalClosureProduceOneConsistentResult()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var attempt = await api.SubmitCorrectionAsync(card);
        var teacher = api.SignIn("teacher");
        var path = Workflow.Cycle(card.Cycle.Id);
        var cancel = new CancelInput(card.Cycle.Version, "Отмена задания");
        var close = new CloseWithExceptionsInput(card.Cycle.Version,
            [new RemarkExceptionInput(card.Remark.Id, attempt.Version, "Проверка прервана")]);
        var responses = await Task.WhenAll(teacher.PostAsJsonAsync($"{path}/cancel", cancel),
            teacher.PostAsJsonAsync($"{path}/close-with-exceptions", close));
        Assert.Single(responses, r => r.IsSuccessStatusCode);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        var cancelled = responses[0].IsSuccessStatusCode;
        var result = await (await teacher.GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Equal(cancelled ? CycleState.Cancelled : CycleState.CompletedWithExceptions, result.Cycle.State);
        Assert.Equal(cancelled ? cancel.Reason : null, result.CancellationReason);
        Assert.Equal(cancelled ? cancel.Reason : close.Exceptions[0].Reason, Assert.Single(result.Exceptions).Reason);
        var history = await (await teacher.GetAsync(Remarks.Card(card.Remark.Id))).ReadAsync<RemarkCard>();
        Assert.False(history.Task!.IsActive);
        Assert.Equal(RemarkState.Excluded, history.Remark.State);
        Assert.Equal(attempt.Id, Assert.Single(history.Attempts).Id);
        await using var db = database.Open();
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "cancel" || a.Action == "closeWithExceptions"));
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "excludeRemark"));
    }

    [Fact]
    public async Task ConcurrentPublicationIsEitherExcludedOrBlockedByCancellation()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        using var teacher = new HttpClient { BaseAddress = api.Client.BaseAddress };
        teacher.DefaultRequestHeaders.Authorization = api.Client.DefaultRequestHeaders.Authorization;
        var reviewer = api.SignIn("vera");
        var path = Workflow.Cycle(cycle.Id);
        var input = new CancelInput(cycle.Version, "Отмена задания");
        var responses = await Task.WhenAll(teacher.PostAsJsonAsync($"{path}/cancel", input),
            reviewer.PublishAsync(orbit.Id, Remarks.Input(cycle, orbit), Guid.NewGuid()));
        var cancelled = await responses[0].ReadAsync<Cycle>();
        Assert.Equal(CycleState.Cancelled, cancelled.State);
        Assert.True(responses[1].StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict);
        var expected = responses[1].IsSuccessStatusCode ? 1 : 0;
        Assert.Equal(new Counts(2, 2, Remarks: expected, Exceptions: expected), cancelled.Counts);
        await using var db = database.Open();
        Assert.Equal(expected, await db.Remarks.CountAsync(r => r.State == RemarkState.Excluded));
        Assert.Equal(expected, await db.ReviewExceptions.CountAsync());
        Assert.False(await db.Remarks.AnyAsync(r => r.State != RemarkState.Excluded));
    }
}
