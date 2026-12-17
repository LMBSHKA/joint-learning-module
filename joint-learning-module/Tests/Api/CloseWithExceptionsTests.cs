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

public class CloseWithExceptionsTests
{
    [Fact]
    public async Task ExceptionalClosurePreservesDecisionsExcludesOnlyOpenRemarksAndKeepsRoleFilteredHistory()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var first = await api.PublishOrbitAsync(cycle);
        var second = await PublishAsync(api.Client, cycle, first.Entry, "Неверное обозначение");
        var third = await PublishAsync(api.Client, cycle, second.Entry, "Нет источника");
        var fourth = await PublishAsync(api.Client, cycle, third.Entry, "Нет единиц измерения");
        await api.AcceptOrbitAsync(first);
        var disputed = await api.DisputeOrbitAsync(second);
        var reject = new ResolveInput(disputed.Version, DisputeDecision.Reject, "Соответствует критерию");
        var rejected = await api.SignIn("teacher").PostAsJsonAsync($"{Remarks.Card(second.Remark.Id)}/resolve",
            reject, Workflow.Json);
        await rejected.ReadAsync<RemarkCard>();
        await api.AcceptOrbitAsync(third);
        var rework = await api.OpenReworkAsync(cycle, fourth.Entry);
        var orbit = rework.Entries.Single(e => e.Id == first.Entry.Id);
        await api.SignIn("mila").HandInAsync(orbit);
        var assigned = await (await api.SignIn("oleg").GetAsync(Remarks.Card(first.Remark.Id))).ReadAsync<RemarkCard>();
        var corrected = await api.SubmitCorrectionAsync(assigned);
        var confirm = $"{Corrections.Attempt(first.Remark.Id, corrected.Id)}/confirm";
        await (await api.SignIn("vera").PostAsJsonAsync(confirm, new ConfirmAttemptInput(corrected.Version)))
            .ReadAsync<RemarkCard>();
        var task = Remarks.Card(third.Remark.Id);
        var current = await (await api.SignIn("oleg").GetAsync(task)).ReadAsync<RemarkCard>();
        var attempt = await api.SubmitCorrectionAsync(current);
        var teacher = api.SignIn("teacher");
        var path = Workflow.Cycle(cycle.Id);
        var ordinary = await (await teacher.GetAsync($"{path}/readiness?action=close")).ReadAsync<Readiness>();
        Assert.False(ordinary.CanProceed);
        Assert.Equal([AllowedAction.CloseWithExceptions], ordinary.AllowedActions);
        var preview = await PreviewAsync(teacher, path);
        Assert.True(preview.CanProceed);
        Assert.Empty(preview.Blockers);
        Assert.Equal(ordinary.OpenRemarks, preview.OpenRemarks);
        Assert.Equal([3, 4], preview.OpenRemarks.Select(r => r.Number));
        Assert.All(preview.OpenRemarks, r => Assert.Equal(orbit.Team, r.Team));
        Assert.Equal(attempt.Version, preview.OpenRemarks[0].Version);
        Assert.Equal(RemarkState.InReview, preview.OpenRemarks[0].State);
        var input = Input(preview);
        var command = $"{path}/close-with-exceptions";
        var response = await teacher.PostAsJsonAsync(command, input);
        var closed = await response.ReadAsync<Cycle>();
        Assert.Equal(CycleState.CompletedWithExceptions, closed.State);
        Assert.Equal(rework.Version + 1, closed.Version);
        Assert.Equal([AllowedAction.ViewResult], closed.AllowedActions);
        var totals = new Counts(2, 2, 2, 4, 0, 1, 1, 2);
        Assert.Equal(totals, closed.Counts);
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsJsonAsync(command, input)).StatusCode);
        var result = await (await teacher.GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.NotNull(result.ClosedAt);
        Assert.Equal(totals, result.Counts);
        Assert.Equal(2, result.Exceptions.Length);
        foreach (var open in preview.OpenRemarks)
        {
            var item = Assert.Single(result.Exceptions, e => e.TargetId == open.RemarkId);
            Assert.Equal(IssueTarget.Remark, item.TargetType);
            Assert.Equal(open.EntryId, item.EntryId);
            Assert.Equal(open.Number, item.RemarkNumber);
            Assert.Equal($"Основание {open.Number}", item.Reason);
        }
        var assignee = api.SignIn("oleg");
        var history = await (await assignee.GetAsync(task)).ReadAsync<RemarkCard>();
        Assert.Equal(RemarkState.Excluded, history.Remark.State);
        Assert.False(history.Task!.IsActive);
        Assert.DoesNotContain(Role.Assignee, history.Entry.Roles);
        Assert.Equal(attempt.Id, Assert.Single(history.Attempts).Id);
        Assert.Empty(history.AllowedActions);
        var reviewer = api.SignIn("vera");
        var review = await (await reviewer.GetAsync($"{Submission.Card(orbit.Id)}/review")).ReadAsync<ReviewCard>();
        Assert.Equal([RemarkState.Confirmed, RemarkState.Rejected, RemarkState.Excluded, RemarkState.Excluded],
            review.Remarks.Select(r => r.State));
        Assert.Equal(Submission.Pdf, await reviewer.GetByteArrayAsync(Submission.FileUrl(assigned.ReviewVersionId)));
        var pending = $"{Corrections.Attempt(third.Remark.Id, attempt.Id)}/confirm";
        var late = await reviewer.PostAsJsonAsync(pending, new ConfirmAttemptInput(history.Version));
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        var other = await (await api.SignIn("ivan").GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Empty(other.Exceptions);
        Assert.Equal(new Counts(1, 1, 1), other.Counts);
        var own = await (await api.SignIn("mila").GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Equal(result.Exceptions, own.Exceptions);
        Assert.Equal(2, own.Counts.Exceptions);
        await using var db = database.Open();
        Assert.Equal(2, await db.AuditLog.CountAsync(a => a.Action == "excludeRemark"));
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "closeWithExceptions"));
    }

    [Fact]
    public async Task EarlierReviewExceptionAndNewRemarkReasonAreCombinedInResult()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var card = await api.PublishOrbitAsync(cycle);
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        await (await api.SignIn("oleg").PostAsJsonAsync(Remarks.Complete(vector.Id),
            new CompleteReviewInput(vector.Version))).ReadAsync<ReviewCard>();
        var teacher = api.SignIn("teacher");
        var path = Workflow.Cycle(cycle.Id);
        var skip = new AddExceptionInput(cycle.Version, IssueTarget.Review, card.Entry.Id, "Рецензент выбыл");
        var ready = await (await teacher.PostAsJsonAsync($"{path}/exceptions", skip, Workflow.Json)).ReadAsync<Readiness>();
        await (await teacher.PostAsJsonAsync($"{path}/open-rework", new OpenReworkInput(ready.Cycle.Version)))
            .ReadAsync<Cycle>();
        var preview = await PreviewAsync(teacher, path);
        var previous = Assert.Single(preview.Exceptions);
        Assert.Equal(skip.Reason, previous.Reason);
        var input = Input(preview);
        var reason = Assert.Single(input.Exceptions);
        Assert.Equal(card.Remark.Id, reason.RemarkId);
        await (await teacher.PostAsJsonAsync($"{path}/close-with-exceptions", input)).ReadAsync<Cycle>();
        var result = await (await teacher.GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Equal(new Counts(2, 2, 1, 1, Exceptions: 2), result.Counts);
        Assert.Contains(previous, result.Exceptions);
        var added = Assert.Single(result.Exceptions, e => e.TargetType == IssueTarget.Remark);
        Assert.Equal(card.Remark.Id, added.TargetId);
        Assert.Equal(reason.Reason.Trim(), added.Reason);
    }

    [Fact]
    public async Task EveryOpenRemarkRequiresExactlyOneCurrentReasonAndTeacherPermission()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var first = await api.PublishOrbitAsync(cycle);
        var second = await PublishAsync(api.Client, cycle, first.Entry, "Нет источника");
        var path = Workflow.Cycle(cycle.Id);
        var command = $"{path}/close-with-exceptions";
        var premature = new CloseWithExceptionsInput(cycle.Version, []);
        var wrong = await api.SignIn("teacher").PostAsJsonAsync(command, premature);
        Assert.Equal(HttpStatusCode.Conflict, wrong.StatusCode);
        await api.OpenReworkAsync(cycle, second.Entry);
        var preview = await PreviewAsync(api.Client, path);
        var input = Input(preview);
        foreach (var name in new[] { "vera", "oleg", "mila" })
            Assert.Equal(HttpStatusCode.Forbidden, (await api.SignIn(name).PostAsJsonAsync(command, input)).StatusCode);
        var teacher = api.SignIn("teacher");
        var a = input.Exceptions[0];
        var b = input.Exceptions[1];
        RemarkExceptionInput[][] invalid =
        [
            [], [a], [a, b, a], [a, null!], [a, b with { Reason = "   " }],
            [a, b with { Reason = new string('я', 2001) }], [a, b with { RemarkId = Guid.NewGuid() }],
            [a, b, b with { RemarkId = first.Entry.Id }]
        ];
        foreach (var items in invalid)
        {
            var bad = await teacher.PostAsJsonAsync(command, input with { Exceptions = items });
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
            Assert.Contains("exceptions", await bad.Content.ReadAsStringAsync());
        }
        var stale = await teacher.PostAsJsonAsync(command, input with { ExpectedVersion = cycle.Version });
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        var clarify = new ClarificationInput(second.Version, "Дополнение");
        var url = $"{Remarks.Card(second.Remark.Id)}/clarifications";
        await (await api.SignIn("vera").PostAsJsonAsync(url, clarify)).ReadAsync<RemarkCard>();
        var conflict = await api.SignIn("teacher").PostAsJsonAsync(command, input);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Contains("VERSION_CONFLICT", await conflict.Content.ReadAsStringAsync());
        await using var db = database.Open();
        Assert.False(await db.ReviewExceptions.AnyAsync());
        Assert.Equal(2, await db.Remarks.CountAsync(r => r.State == RemarkState.New));
        Assert.Equal(preview.Cycle.Version, (await db.ReviewCycles.SingleAsync()).Version);
        Assert.False(await db.AuditLog.AnyAsync(a => a.Action == "excludeRemark" || a.Action == "closeWithExceptions"));
    }

    [Fact]
    public async Task FailedExceptionInsertRollsBackCycleTaskAndAudit()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var path = Workflow.Cycle(card.Cycle.Id);
        var teacher = api.SignIn("teacher");
        var input = Input(await PreviewAsync(teacher, path));
        await using var db = database.Open();
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE review_exceptions ADD CONSTRAINT fail_insert CHECK (false)");
        else
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER fail_insert BEFORE INSERT ON review_exceptions
                BEGIN SELECT RAISE(ABORT, 'exception insert failed'); END;
                """);
        var response = await teacher.PostAsJsonAsync($"{path}/close-with-exceptions", input);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var saved = await (await teacher.GetAsync(Remarks.Card(card.Remark.Id))).ReadAsync<RemarkCard>();
        Assert.Equal(card.Cycle, saved.Cycle);
        Assert.Equal(card.Version, saved.Version);
        Assert.Equal(card.Task, saved.Task);
        Assert.True(saved.Task!.IsActive);
        Assert.False(await db.ReviewExceptions.AnyAsync());
        Assert.False(await db.AuditLog.AnyAsync(a => a.Action == "excludeRemark" || a.Action == "closeWithExceptions"));
    }

    [Fact]
    public async Task NoExceptionsRequiresOrdinaryClosure()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var rework = await api.OpenReworkAsync(cycle, cycle.Entries.Single(e => e.Team.Name == "Орбита"));
        var path = Workflow.Cycle(cycle.Id);
        var blocked = await PreviewAsync(api.Client, path);
        Assert.False(blocked.CanProceed);
        Assert.Equal("NO_EXCEPTIONS", Assert.Single(blocked.Blockers).Code);
        Assert.Empty(blocked.AllowedActions);
        var response = await api.Client.PostAsJsonAsync($"{path}/close-with-exceptions", Input(blocked));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await (await api.Client.PostAsJsonAsync($"{path}/close", new CloseInput(rework.Version))).ReadAsync<Cycle>();
    }

    [Fact]
    public async Task MissingPinnedPdfIsRecheckedAndBlocksBothClosures()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        var teacher = api.SignIn("teacher");
        var path = Workflow.Cycle(card.Cycle.Id);
        var input = Input(await PreviewAsync(teacher, path));
        await using var db = database.Open();
        var key = await db.WorkVersions.Where(v => v.Id == card.ReviewVersionId)
            .Select(v => v.Artifact.ObjectKey).SingleAsync();
        File.Delete(Path.Combine(api.PdfDirectory, key));
        foreach (var action in new[] { "close", "closeWithExceptions" })
        {
            var preview = await (await teacher.GetAsync($"{path}/readiness?action={action}")).ReadAsync<Readiness>();
            Assert.False(preview.CanProceed);
            Assert.Empty(preview.AllowedActions);
            Assert.Contains(preview.Blockers, issue => issue.Code == "FILE_NOT_READY");
        }
        var response = await teacher.PostAsJsonAsync($"{path}/close-with-exceptions", input);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("FILE_NOT_READY", await response.Content.ReadAsStringAsync());
        Assert.False(await db.ReviewExceptions.AnyAsync());
        Assert.Equal(CycleState.Rework, (await db.ReviewCycles.SingleAsync()).State);
    }

    [Fact]
    public async Task ConcurrentCorrectionAndClosureCannotBothApplyToTheSameRemarkVersion()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var card = await api.PrepareAttemptAsync(database);
        using var assignee = new HttpClient { BaseAddress = api.Client.BaseAddress };
        assignee.DefaultRequestHeaders.Authorization = api.Client.DefaultRequestHeaders.Authorization;
        var teacher = api.SignIn("teacher");
        var path = Workflow.Cycle(card.Cycle.Id);
        var input = Input(await PreviewAsync(teacher, path));
        var responses = await Task.WhenAll(teacher.PostAsJsonAsync($"{path}/close-with-exceptions", input),
            assignee.AttemptAsync(card.Remark.Id, Corrections.Input(card), Guid.NewGuid()));
        Assert.Single(responses, r => r.IsSuccessStatusCode);
        var loser = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Contains("VERSION_CONFLICT", await loser.Content.ReadAsStringAsync());
        var closed = responses[0].IsSuccessStatusCode;
        await using var db = database.Open();
        Assert.Equal(closed, await db.ReviewExceptions.AnyAsync());
        Assert.Equal(!closed, await db.CorrectionAttempts.AnyAsync());
        Assert.Equal(closed ? RemarkState.Excluded : RemarkState.InReview, (await db.Remarks.SingleAsync()).State);
        Assert.Equal(closed ? CycleState.CompletedWithExceptions : CycleState.Rework, (await db.ReviewCycles.SingleAsync()).State);
    }

    private static async Task<RemarkCard> PublishAsync(HttpClient reviewer, Cycle cycle, EntrySummary entry,
        string problem) =>
        await (await reviewer.PublishAsync(entry.Id, Remarks.Input(cycle, entry) with { Problem = problem },
            Guid.NewGuid())).ReadAsync<RemarkCard>(HttpStatusCode.Created);

    private static async Task<Readiness> PreviewAsync(HttpClient teacher, string path) =>
        await (await teacher.GetAsync($"{path}/readiness?action=closeWithExceptions")).ReadAsync<Readiness>();

    private static CloseWithExceptionsInput Input(Readiness preview) =>
        new(preview.Cycle.Version, preview.OpenRemarks.Select(r =>
            new RemarkExceptionInput(r.RemarkId, r.Version, $"  Основание {r.Number}  ")).ToArray());
}
