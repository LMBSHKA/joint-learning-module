using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class OpenReviewTests
{
    [Fact]
    public async Task BothSubmissionsAreRequiredAndOnlyTheTeacherCanPinThem()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        var teacher = api.Client;
        var path = Workflow.Cycle(cycle.Id);
        var command = $"{path}/open-review";
        var check = $"{path}/readiness?action=openReview";
        var input = new OpenReviewInput(cycle.Version);
        var empty = await (await teacher.GetAsync(check)).ReadAsync<Readiness>();
        Assert.False(empty.CanProceed);
        Assert.Equal(2, empty.Blockers.Length);

        var first = await api.SignIn("mila").HandInAsync(orbit);
        var file = Submission.FileUrl(first.Versions[0].Id);
        Assert.Equal(HttpStatusCode.NotFound, (await api.SignIn("vera").GetAsync(file)).StatusCode);
        var partial = await (await api.SignIn("teacher").GetAsync(check)).ReadAsync<Readiness>();
        Assert.Equal(Transition.OpenReview, partial.Action);
        Assert.Equal(1, partial.Counts.Submitted);
        var missing = Assert.Single(partial.Blockers);
        Assert.Equal("MISSING_WORK", missing.Code);
        Assert.Equal(vector.Team, missing.Team);
        Assert.Equal(vector.Id, missing.TargetId);
        var blocked = await (await teacher.PostAsJsonAsync(command, input)).ReadAsync<JsonElement>(HttpStatusCode.Conflict);
        Assert.Equal("MISSING_WORK", blocked.GetProperty("blockers")[0].GetProperty("code").GetString());
        var unchanged = await (await teacher.GetAsync(path)).ReadAsync<Cycle>();
        Assert.Equal(cycle.Version, unchanged.Version);
        Assert.All(unchanged.Entries, entry => Assert.Null(entry.ReviewVersionId));

        var second = await api.SignIn("ivan").HandInAsync(vector);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client.GetAsync(check)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.Client.PostAsJsonAsync(command, input)).StatusCode);
        var ready = await (await api.SignIn("teacher").GetAsync(check)).ReadAsync<Readiness>();
        Assert.True(ready.CanProceed);
        Assert.Equal([AllowedAction.OpenReview], ready.AllowedActions);
        Assert.Equal(2, ready.Counts.Submitted);
        var stale = await teacher.PostAsJsonAsync(command, new OpenReviewInput(cycle.Version - 1));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var opened = await (await teacher.PostAsJsonAsync(command, input)).ReadAsync<Cycle>();
        Assert.Equal(CycleState.Review, opened.State);
        Assert.Equal(cycle.Version + 1, opened.Version);
        Assert.Equal(cycle.Deadlines.ReviewDueAt, opened.NextDueAt);
        Assert.Equal(2, opened.Counts.Submitted);
        foreach (var submitted in new[] { first, second })
        {
            var pinned = opened.Entries.Single(e => e.Id == submitted.Summary.Id);
            Assert.Equal(submitted.Versions[0].Id, pinned.ReviewVersionId);
            Assert.Equal(submitted.Summary.Version + 1, pinned.Version);
            Assert.Equal(ReviewState.Open, pinned.ReviewState);
        }
        Assert.Equal(HttpStatusCode.Conflict, (await teacher.PostAsJsonAsync(command, input)).StatusCode);
        var reviewer = api.SignIn("vera");
        var card = await (await reviewer.GetAsync(Submission.Card(orbit.Id))).ReadAsync<Entry>();
        Assert.True(Assert.Single(card.Versions).IsReviewVersion);
        Assert.Null(card.Summary.AssignmentReason);
        Assert.Equal([Role.Reviewer], card.Summary.Roles);
        Assert.Equal(Submission.Pdf, await reviewer.GetByteArrayAsync(file));
        Assert.Equal(HttpStatusCode.NotFound, (await api.SignIn("ivan").GetAsync(file)).StatusCode);
        Assert.Equal(Submission.Pdf, await api.SignIn("oleg").GetByteArrayAsync(Submission.FileUrl(second.Versions[0].Id)));

        await using var db = database.Open();
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "openReview"));
        Assert.Equal(2, await db.ReviewEntries.CountAsync(e => e.ReviewVersionId != null));
        await db.ReviewerAssignments.Where(a => a.ReviewEntryId == orbit.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.EndedAt, DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.NotFound, (await api.SignIn("vera").GetAsync(file)).StatusCode);
    }

    [Fact]
    public async Task MissingFileAfterPreviewBlocksTransitionWithoutPartialChanges()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        foreach (var entry in cycle.Entries)
            await api.SignIn(entry.Team.Name == "Орбита" ? "mila" : "ivan").HandInAsync(entry);

        var client = api.SignIn("teacher");
        var path = Workflow.Cycle(cycle.Id);
        var check = await (await client.GetAsync($"{path}/readiness?action=openReview")).ReadAsync<Readiness>();
        Assert.True(check.CanProceed);
        File.Delete(Directory.GetFiles(api.PdfDirectory).First());

        var response = await client.PostAsJsonAsync($"{path}/open-review", new OpenReviewInput(check.Cycle.Version));
        var error = await response.ReadAsync<JsonElement>(HttpStatusCode.Conflict);
        Assert.Equal("FILE_NOT_READY", error.GetProperty("blockers")[0].GetProperty("code").GetString());
        await using var db = database.Open();
        Assert.False(await db.ReviewEntries.AnyAsync(e => e.ReviewVersionId != null));
        Assert.Equal(CycleState.Submission, (await db.ReviewCycles.SingleAsync()).State);
        Assert.False(await db.AuditLog.AnyAsync(e => e.Action == "openReview"));
    }
}
