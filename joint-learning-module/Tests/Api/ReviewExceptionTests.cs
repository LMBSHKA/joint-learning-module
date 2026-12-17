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

public class ReviewExceptionTests
{
    [Fact]
    public async Task MissingWorkAndMissingReviewNeedSeparateReasonsAndExplicitTransitions()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var started = await api.SignIn("teacher").StartAsync(database);
        var orbit = started.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = started.Entries.Single(e => e.Team.Name == "Вектор");
        var path = Workflow.Cycle(started.Id);
        var upload = await api.SignIn("mila").UploadAsync(orbit.Id);
        await api.Client.CheckAsync(upload.Id);
        await api.SignIn("ivan").HandInAsync(vector);
        var teacher = api.SignIn("teacher");
        var before = await (await teacher.GetAsync($"{path}/readiness?action=openReview")).ReadAsync<Readiness>();
        Assert.Contains(AllowedAction.AddException, before.AllowedActions);
        Assert.Equal("MISSING_WORK", Assert.Single(before.Blockers).Code);
        var work = new AddExceptionInput(before.Cycle.Version, IssueTarget.Work, orbit.Id, "  Нет файла  ");
        var ready = await (await SkipAsync(teacher, started.Id, work)).ReadAsync<Readiness>();
        Assert.True(ready.CanProceed);
        Assert.Equal(CycleState.Submission, ready.Cycle.State);
        Assert.Equal(started.Version + 1, ready.Cycle.Version);
        Assert.Equal([AllowedAction.OpenReview], ready.AllowedActions);
        Assert.Equal(new Counts(2, 1, Exceptions: 1), ready.Counts);
        var first = Assert.Single(ready.Exceptions);
        Assert.Equal(orbit.Team, first.Team);
        Assert.Equal(work.Reason.Trim(), first.Reason);
        Assert.Equal(work.TargetType, first.TargetType);

        var coordinator = api.SignIn("mila");
        var excluded = await (await coordinator.GetAsync(Submission.Card(orbit.Id))).ReadAsync<Entry>();
        Assert.True(excluded.Summary.WorkExcluded);
        Assert.Empty(excluded.Versions);
        Assert.DoesNotContain(AllowedAction.UploadFile, excluded.Summary.AllowedActions);
        Assert.DoesNotContain(AllowedAction.SubmitVersion, excluded.Summary.AllowedActions);
        var refused = await coordinator.SubmitAsync(excluded.Summary, upload.Id, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        api.SignIn("teacher");
        var stale = await teacher.PostAsJsonAsync($"{path}/open-review", new OpenReviewInput(started.Version));
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        var opened = await (await teacher.PostAsJsonAsync($"{path}/open-review", new OpenReviewInput(ready.Cycle.Version)))
            .ReadAsync<Cycle>();
        Assert.Equal(CycleState.Review, opened.State);
        var unpinned = opened.Entries.Single(e => e.Id == orbit.Id);
        Assert.Null(unpinned.ReviewVersionId);
        Assert.Null(unpinned.LatestVersionNumber);
        Assert.Equal(ReviewState.NotStarted, unpinned.ReviewState);
        Assert.Contains(AllowedAction.AddException, unpinned.AllowedActions);
        var pinned = opened.Entries.Single(e => e.Id == vector.Id);
        Assert.NotNull(pinned.ReviewVersionId);
        await (await api.SignIn("oleg").PostAsJsonAsync(Remarks.Complete(vector.Id),
            new CompleteReviewInput(pinned.Version))).ReadAsync<ReviewCard>();
        api.SignIn("teacher");
        var check = $"{path}/readiness?action=openRework";
        var partial = await (await teacher.GetAsync(check)).ReadAsync<Readiness>();
        Assert.False(partial.CanProceed);
        Assert.Equal(first, Assert.Single(partial.Exceptions));
        var missing = Assert.Single(partial.Blockers);
        Assert.Equal("MISSING_REVIEW", missing.Code);
        Assert.Equal(IssueTarget.Review, missing.TargetType);
        Assert.Equal(orbit.Id, missing.TargetId);
        var blocked = await teacher.PostAsJsonAsync($"{path}/open-rework", new OpenReworkInput(opened.Version));
        Assert.Contains("MISSING_REVIEW", await blocked.Content.ReadAsStringAsync());
        var review = new AddExceptionInput(opened.Version, IssueTarget.Review, orbit.Id, "Проверка невозможна");
        var complete = await (await SkipAsync(teacher, opened.Id, review)).ReadAsync<Readiness>();
        Assert.True(complete.CanProceed);
        Assert.Equal(CycleState.Review, complete.Cycle.State);
        Assert.Equal([AllowedAction.OpenRework], complete.AllowedActions);
        var totals = new Counts(2, 1, 1, Exceptions: 2);
        Assert.Equal(totals, complete.Counts);
        var rework = await (await teacher.PostAsJsonAsync($"{path}/open-rework", new OpenReworkInput(complete.Cycle.Version)))
            .ReadAsync<Cycle>();
        Assert.Equal(totals, rework.Counts);
        var skipped = rework.Entries.Single(e => e.Id == orbit.Id);
        Assert.Equal(ReviewState.Excluded, skipped.ReviewState);
        Assert.Null(skipped.ReviewCompletedBy);
        var result = await (await teacher.GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Equal(totals, result.Counts);
        Assert.Equal(complete.Exceptions, result.Exceptions);
        Assert.Equal(first, result.Exceptions[0]);
        Assert.Equal(review.TargetType, result.Exceptions[1].TargetType);
        Assert.Equal(review.Reason, result.Exceptions[1].Reason);
        var close = await (await teacher.GetAsync($"{path}/readiness?action=close")).ReadAsync<Readiness>();
        Assert.False(close.CanProceed);
        Assert.Equal("EXCEPTIONS_EXIST", Assert.Single(close.Blockers).Code);
        Assert.DoesNotContain(AllowedAction.Close, close.AllowedActions);
        var denied = await teacher.PostAsJsonAsync($"{path}/close", new CloseInput(rework.Version));
        Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
        Assert.Contains("EXCEPTIONS_EXIST", await denied.Content.ReadAsStringAsync());
        var other = await (await api.SignIn("ivan").GetAsync(path)).ReadAsync<Cycle>();
        Assert.Equal(0, other.Counts.Exceptions);
        Assert.Equal(vector.Id, Assert.Single(other.Entries).Id);
        await using var db = database.Open();
        Assert.Equal(2, await db.ReviewExceptions.CountAsync());
        Assert.Equal(2, await db.AuditLog.CountAsync(a => a.Action == "addException"));
        Assert.Equal(vector.Id, (await db.WorkVersions.SingleAsync()).ReviewEntryId);
        Assert.Equal(vector.Id, (await db.ReviewCompletions.SingleAsync()).ReviewEntryId);
        Assert.Equal(CycleState.Rework, (await db.ReviewCycles.SingleAsync()).State);
        api.SignIn("teacher");
        Assert.Equal([AllowedAction.CloseWithExceptions], close.AllowedActions);
        var preview = await (await teacher.GetAsync($"{path}/readiness?action=closeWithExceptions")).ReadAsync<Readiness>();
        Assert.True(preview.CanProceed);
        Assert.Equal(result.Exceptions, preview.Exceptions);
        Assert.Empty(preview.OpenRemarks);
        var input = new CloseWithExceptionsInput(preview.Cycle.Version, []);
        var closed = await (await teacher.PostAsJsonAsync($"{path}/close-with-exceptions", input)).ReadAsync<Cycle>();
        Assert.Equal(CycleState.CompletedWithExceptions, closed.State);
        Assert.Equal(totals, closed.Counts);
        var own = await (await api.SignIn("mila").GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Equal(result.Exceptions, own.Exceptions);
        Assert.Equal(2, own.Counts.Exceptions);
        var unrelated = await (await api.SignIn("ivan").GetAsync($"{path}/result")).ReadAsync<CycleResult>();
        Assert.Empty(unrelated.Exceptions);
        Assert.Equal(0, unrelated.Counts.Exceptions);
        Assert.Equal(2, await db.ReviewExceptions.CountAsync());
    }

    [Fact]
    public async Task ExcludedReviewKeepsPublishedRemarksButBlocksNewPublicationAndCompletion()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var first = await api.PublishOrbitAsync(cycle);
        var id = first.Entry.Id;
        var input = new AddExceptionInput(cycle.Version, IssueTarget.Review, id, "Рецензент выбыл");
        var readiness = await (await SkipAsync(api.SignIn("teacher"), cycle.Id, input)).ReadAsync<Readiness>();
        Assert.False(readiness.CanProceed);
        Assert.NotEqual(id, Assert.Single(readiness.Blockers).TargetId);
        var reviewer = api.SignIn("vera");
        var current = await (await reviewer.GetAsync($"{Submission.Card(id)}/review")).ReadAsync<ReviewCard>();
        Assert.Equal(ReviewState.Excluded, current.Entry.ReviewState);
        Assert.Equal(first.Remark, Assert.Single(current.Remarks));
        Assert.Null(current.CompletedAt);
        Assert.Null(current.NoRemarks);
        Assert.DoesNotContain(AllowedAction.PublishRemark, current.Entry.AllowedActions);
        Assert.DoesNotContain(AllowedAction.CompleteReview, current.Entry.AllowedActions);
        var publish = await reviewer.PublishAsync(id, Remarks.Input(cycle, current.Entry), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, publish.StatusCode);
        var complete = await reviewer.PostAsJsonAsync(Remarks.Complete(id), new CompleteReviewInput(current.Entry.Version));
        Assert.Equal(HttpStatusCode.Conflict, complete.StatusCode);
        await using var db = database.Open();
        Assert.Equal(first.Remark.Id, (await db.Remarks.SingleAsync()).Id);
        Assert.False(await db.ReviewCompletions.AnyAsync());
    }

    [Fact]
    public async Task TeacherMaySkipOnlyMissingObjectOfCurrentStageEvenAfterDeadline()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        var input = new AddExceptionInput(cycle.Version, IssueTarget.Work, orbit.Id, "Нет файла");
        Assert.Equal(HttpStatusCode.Forbidden, (await SkipAsync(api.SignIn("mila"), cycle.Id, input)).StatusCode);
        await api.SignIn("ivan").HandInAsync(vector);
        var teacher = api.SignIn("teacher");
        foreach (var invalid in new[]
        {
            input with { Reason = " " }, input with { Reason = new string('я', 2001) },
            input with { TargetType = IssueTarget.Remark }
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await SkipAsync(teacher, cycle.Id, invalid)).StatusCode);
        var absent = await SkipAsync(teacher, cycle.Id, input with { TargetId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
        var wrongStage = await SkipAsync(teacher, cycle.Id, input with { TargetType = IssueTarget.Review });
        Assert.Equal(HttpStatusCode.Conflict, wrongStage.StatusCode);
        var submitted = await SkipAsync(teacher, cycle.Id, input with { TargetId = vector.Id });
        Assert.Equal(HttpStatusCode.Conflict, submitted.StatusCode);
        await using var db = database.Open();
        var past = DateTimeOffset.UtcNow.AddMinutes(-1);
        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.SubmissionDueAt, past));
        var saved = await (await SkipAsync(teacher, cycle.Id, input)).ReadAsync<Readiness>();
        var repeated = await SkipAsync(teacher, cycle.Id, input with { ExpectedVersion = saved.Cycle.Version });
        Assert.Equal(HttpStatusCode.Conflict, repeated.StatusCode);
        var stale = await SkipAsync(teacher, cycle.Id, input);
        Assert.Contains("VERSION_CONFLICT", await stale.Content.ReadAsStringAsync());
        Assert.Equal(1, await db.ReviewExceptions.CountAsync());
        var audit = await db.AuditLog.SingleAsync(a => a.Action == "addException");
        Assert.Equal(input.Reason, audit.Reason);
        Assert.Equal(cycle.Id, audit.EntityId);
    }

    [Fact]
    public async Task ConcurrentSubmissionAndExceptionCannotBothWin()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        using var teacher = new HttpClient { BaseAddress = api.Client.BaseAddress };
        teacher.DefaultRequestHeaders.Authorization = api.Client.DefaultRequestHeaders.Authorization;
        var coordinator = api.SignIn("mila");
        var upload = await coordinator.UploadAsync(orbit.Id);
        await coordinator.CheckAsync(upload.Id);
        var input = new AddExceptionInput(cycle.Version, IssueTarget.Work, orbit.Id, "Нет файла");
        var results = await Task.WhenAll(SkipAsync(teacher, cycle.Id, input),
            coordinator.SubmitAsync(orbit, upload.Id, Guid.NewGuid()));
        Assert.Single(results, r => r.IsSuccessStatusCode);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        await using var db = database.Open();
        Assert.Equal(results[0].IsSuccessStatusCode, await db.ReviewExceptions.AnyAsync());
        Assert.Equal(results[1].IsSuccessStatusCode, await db.WorkVersions.AnyAsync());
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "addException" || a.Action == "submitVersion"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConcurrentReviewCommandCannotCommitAfterException(bool complete)
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        using var teacher = new HttpClient { BaseAddress = api.Client.BaseAddress };
        teacher.DefaultRequestHeaders.Authorization = api.Client.DefaultRequestHeaders.Authorization;
        var reviewer = api.SignIn("vera");
        var input = new AddExceptionInput(cycle.Version, IssueTarget.Review, orbit.Id, "Проверка не завершена");
        var responses = await Task.WhenAll(SkipAsync(teacher, cycle.Id, input), complete
            ? reviewer.PostAsJsonAsync(Remarks.Complete(orbit.Id), new CompleteReviewInput(orbit.Version))
            : reviewer.PublishAsync(orbit.Id, Remarks.Input(cycle, orbit), Guid.NewGuid()));
        await using var db = database.Open();
        if (complete)
        {
            Assert.Single(responses, r => r.IsSuccessStatusCode);
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
            Assert.Equal(responses[1].IsSuccessStatusCode, await db.ReviewCompletions.AnyAsync());
        }
        else
        {
            Assert.True(responses[0].IsSuccessStatusCode);
            Assert.True(responses[1].StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict);
            if (responses[1].IsSuccessStatusCode)
                Assert.True((await db.Remarks.SingleAsync()).PublishedAt <= (await db.ReviewExceptions.SingleAsync()).CreatedAt);
            else
                Assert.False(await db.Remarks.AnyAsync());
        }
        Assert.Equal(responses[0].IsSuccessStatusCode, await db.ReviewExceptions.AnyAsync());
    }

    [Fact]
    public async Task EqualExceptionTimesUseRecordIdsBeforeTargetTypesOrTargetIds()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var teacher = api.SignIn("teacher");
        var cycle = await teacher.StartAsync(database);
        var path = Workflow.Cycle(cycle.Id);
        var ids = cycle.Entries.Select(e => e.Id).Order().ToArray();
        await using var db = database.Open();
        var actor = await db.Users.SingleAsync(u => u.Subject == "demo:teacher");
        var time = DateTimeOffset.UtcNow;
        ReviewException Item(int number, Guid entryId, IssueTarget type) => new()
        {
            Id = Guid.Parse($"00000000-0000-4000-8000-{number:D12}"),
            CycleId = cycle.Id,
            ReviewEntryId = entryId,
            TargetId = entryId,
            TargetType = type,
            CreatedAt = time,
            CreatedBy = actor.Id,
            Reason = $"Основание {number}"
        };

        db.ReviewExceptions.AddRange(Item(3, ids[0], IssueTarget.Work), Item(2, ids[1], IssueTarget.Work));
        await db.SaveChangesAsync();
        await (await teacher.PostAsJsonAsync($"{path}/open-review", new OpenReviewInput(cycle.Version))).ReadAsync<Cycle>();
        db.ReviewExceptions.Add(Item(1, ids[0], IssueTarget.Review));
        await db.SaveChangesAsync();

        var ready = await (await teacher.GetAsync($"{path}/readiness?action=openRework")).ReadAsync<Readiness>();
        Assert.Equal(["Основание 1", "Основание 2", "Основание 3"], ready.Exceptions.Select(e => e.Reason));
    }

    private static Task<HttpResponseMessage> SkipAsync(HttpClient client, Guid cycleId, AddExceptionInput input) =>
        client.PostAsJsonAsync($"{Workflow.Cycle(cycleId)}/exceptions", input, Workflow.Json);
}
