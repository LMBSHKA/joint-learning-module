using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;
using ReviewCard = Application.DTO.Entries.Review;

namespace Tests.Api;

public class CompletionTests
{
    [Fact]
    public async Task TwoExplicitReviewsAndTeacherTransitionsCompleteTheCycleWithoutRemarks()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        var path = Workflow.Cycle(cycle.Id);
        var check = $"{path}/readiness?action=openRework";
        var open = $"{path}/open-rework";
        var close = $"{path}/close";
        var result = $"{path}/result";
        var input = new OpenReworkInput(cycle.Version);
        var empty = await (await api.Client.GetAsync(check)).ReadAsync<Readiness>();
        Assert.False(empty.CanProceed);
        Assert.Equal(2, empty.Blockers.Length);
        Assert.Equal(0, empty.Counts.ReviewsCompleted);
        Assert.Equal(HttpStatusCode.Conflict, (await api.Client.GetAsync(result)).StatusCode);

        await CompleteAsync(api, orbit, "vera");
        var partial = await (await api.SignIn("teacher").GetAsync(check)).ReadAsync<Readiness>();
        Assert.Equal(1, partial.Counts.ReviewsCompleted);
        Assert.False(partial.CanProceed);
        var missing = Assert.Single(partial.Blockers);
        Assert.Equal("MISSING_REVIEW", missing.Code);
        Assert.Equal(IssueTarget.Review, missing.TargetType);
        Assert.Equal(vector.Id, missing.TargetId);
        Assert.Equal(vector.Team, missing.Team);
        var blocked = await (await api.Client.PostAsJsonAsync(open, input)).ReadAsync<JsonElement>(HttpStatusCode.Conflict);
        Assert.Equal("MISSING_REVIEW", blocked.GetProperty("blockers")[0].GetProperty("code").GetString());

        await CompleteAsync(api, vector, "oleg");
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client.GetAsync(check)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client.PostAsJsonAsync(open, input)).StatusCode);
        var teacher = api.SignIn("teacher");
        var ready = await (await teacher.GetAsync(check)).ReadAsync<Readiness>();
        Assert.Equal(CycleState.Review, ready.Cycle.State);
        Assert.Equal([AllowedAction.OpenRework], ready.AllowedActions);
        Assert.Equal(new Counts(2, 2, 2), ready.Counts);
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsJsonAsync(close, new CloseInput(cycle.Version))).StatusCode);
        var stale = await teacher.PostAsJsonAsync(open, new OpenReworkInput(cycle.Version - 1));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var rework = await (await teacher.PostAsJsonAsync(open, input)).ReadAsync<Cycle>();
        Assert.Equal(CycleState.Rework, rework.State);
        Assert.Equal(cycle.Version + 1, rework.Version);
        Assert.Equal(cycle.Deadlines.ReworkDueAt, rework.NextDueAt);
        var preview = await (await teacher.GetAsync(result)).ReadAsync<CycleResult>();
        Assert.Null(preview.ClosedAt);
        Assert.Equal(ready.Counts, preview.Counts);
        var finalCheck = await (await teacher.GetAsync($"{path}/readiness?action=close")).ReadAsync<Readiness>();
        Assert.True(finalCheck.CanProceed);
        Assert.Equal([AllowedAction.Close], finalCheck.AllowedActions);
        var finish = new CloseInput(finalCheck.Cycle.Version);
        var member = api.SignIn("mila");
        Assert.Equal(HttpStatusCode.Conflict, (await member.GetAsync(result)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsJsonAsync(close, finish)).StatusCode);
        api.SignIn("teacher");
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsJsonAsync(close, new CloseInput(cycle.Version))).StatusCode);
        var closed = await (await teacher.PostAsJsonAsync(close, finish)).ReadAsync<Cycle>();
        Assert.Equal(CycleState.Completed, closed.State);
        Assert.Equal(rework.Version + 1, closed.Version);
        Assert.Null(closed.NextDueAt);
        Assert.Equal([AllowedAction.ViewResult], closed.AllowedActions);
        var summary = await (await teacher.GetAsync(result)).ReadAsync<CycleResult>();
        Assert.NotNull(summary.ClosedAt);
        Assert.Equal(new Counts(2, 2, 2), summary.Counts);
        Assert.All(summary.Entries, entry => Assert.Equal(ReviewState.CompletedWithoutRemarks, entry.ReviewState));
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsJsonAsync(close, new CloseInput(closed.Version))).StatusCode);
        var personal = await (await api.SignIn("mila").GetAsync(result)).ReadAsync<CycleResult>();
        Assert.Equal(orbit.Id, Assert.Single(personal.Entries).Id);
        Assert.Equal(new Counts(1, 1, 1), personal.Counts);
        var own = await (await member.GetAsync(Submission.Card(orbit.Id))).ReadAsync<Entry>();
        var submit = await member.SubmitAsync(own.Summary, Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, submit.StatusCode);
        var reviewer = api.SignIn("vera");
        var review = $"{Submission.Card(orbit.Id)}/review";
        var saved = await (await reviewer.GetAsync(review)).ReadAsync<ReviewCard>();
        Assert.True(saved.NoRemarks);
        Assert.Equal(Submission.Pdf, await reviewer.GetByteArrayAsync(Submission.FileUrl(saved.ReviewVersion.Id)));
        var retry = await reviewer.PostAsJsonAsync($"{review}/complete", new CompleteReviewInput(saved.Entry.Version));
        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);

        await using var db = database.Open();
        Assert.Equal(summary.ClosedAt, (await db.ReviewCycles.SingleAsync()).ClosedAt);
        Assert.Equal(2, await db.ReviewCompletions.CountAsync());
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "openRework"));
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "close"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TransitionRechecksReviewsAfterSuccessfulPreview(bool closing)
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        foreach (var entry in cycle.Entries)
            await CompleteAsync(api, entry, entry.Team.Name == "Орбита" ? "vera" : "oleg");
        var path = Workflow.Cycle(cycle.Id);
        var teacher = api.SignIn("teacher");
        if (closing)
            cycle = await (await teacher.PostAsJsonAsync($"{path}/open-rework", new OpenReworkInput(cycle.Version)))
                .ReadAsync<Cycle>();
        var action = closing ? "close" : "openRework";
        var command = closing ? "close" : "open-rework";
        var preview = await (await teacher.GetAsync($"{path}/readiness?action={action}")).ReadAsync<Readiness>();
        Assert.True(preview.CanProceed);
        await using var db = database.Open();
        await db.ReviewerAssignments.Where(a => a.ReviewEntryId == cycle.Entries[0].Id)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.EndedAt, DateTimeOffset.UtcNow));
        var response = await teacher.PostAsJsonAsync($"{path}/{command}", new { expectedVersion = cycle.Version });
        var error = await response.ReadAsync<JsonElement>(HttpStatusCode.Conflict);
        Assert.Equal("MISSING_REVIEW", error.GetProperty("blockers")[0].GetProperty("code").GetString());
        var unchanged = await db.ReviewCycles.SingleAsync();
        Assert.Equal(cycle.Version, unchanged.Version);
        Assert.Equal(cycle.State, unchanged.State);
        Assert.Null(unchanged.ClosedAt);
        Assert.False(await db.AuditLog.AnyAsync(e => e.Action == action));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingOrCorruptedPinnedFileBlocksClosingAfterSuccessfulPreview(bool corrupt)
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        foreach (var entry in cycle.Entries)
            await CompleteAsync(api, entry, entry.Team.Name == "Орбита" ? "vera" : "oleg");
        var path = Workflow.Cycle(cycle.Id);
        var teacher = api.SignIn("teacher");
        var rework = await (await teacher.PostAsJsonAsync($"{path}/open-rework", new OpenReworkInput(cycle.Version)))
            .ReadAsync<Cycle>();
        var check = $"{path}/readiness?action=close";
        var preview = await (await teacher.GetAsync(check)).ReadAsync<Readiness>();
        Assert.True(preview.CanProceed);

        await using var db = database.Open();
        var work = rework.Entries[0];
        var key = await db.WorkVersions.Where(v => v.Id == work.ReviewVersionId)
            .Select(v => v.Artifact.ObjectKey).SingleAsync();
        var file = Path.Combine(api.PdfDirectory, key);
        if (corrupt)
        {
            var bytes = await File.ReadAllBytesAsync(file);
            bytes[7]++;
            await File.WriteAllBytesAsync(file, bytes);
        }
        else
            File.Delete(file);

        var response = await teacher.PostAsJsonAsync($"{path}/close", new CloseInput(preview.Cycle.Version));
        var error = await response.ReadAsync<JsonElement>(HttpStatusCode.Conflict);
        var blocker = error.GetProperty("blockers")[0];
        Assert.Equal("FILE_NOT_READY", blocker.GetProperty("code").GetString());
        Assert.Equal(work.Id, blocker.GetProperty("targetId").GetGuid());
        var blocked = await (await teacher.GetAsync(check)).ReadAsync<Readiness>();
        Assert.False(blocked.CanProceed);
        var issue = Assert.Single(blocked.Blockers);
        Assert.Equal("FILE_NOT_READY", issue.Code);
        Assert.Equal(IssueTarget.Work, issue.TargetType);
        Assert.Equal(work.Id, issue.TargetId);
        Assert.Equal(work.Team, issue.Team);
        var unchanged = await db.ReviewCycles.SingleAsync();
        Assert.Equal(CycleState.Rework, unchanged.State);
        Assert.Equal(rework.Version, unchanged.Version);
        Assert.Null(unchanged.ClosedAt);
        Assert.False(await db.AuditLog.AnyAsync(e => e.Action == "close"));
    }

    private static async Task CompleteAsync(ApiHost api, EntrySummary entry, string reviewer)
    {
        var url = $"{Submission.Card(entry.Id)}/review/complete";
        var response = await api.SignIn(reviewer).PostAsJsonAsync(url, new CompleteReviewInput(entry.Version));
        Assert.True((await response.ReadAsync<ReviewCard>()).NoRemarks);
    }
}
