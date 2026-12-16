using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.DTO.Entries;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Tests.Support;
using ReviewCard = Application.DTO.Entries.Review;

namespace Tests.Api;

public class ReviewTests
{
    [Fact]
    public async Task AssignedReviewerSeesPinnedVersionAndExplicitlyCompletesOnce()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var url = $"{Submission.Card(orbit.Id)}/review";
        var command = $"{url}/complete";
        var input = new CompleteReviewInput(orbit.Version);
        foreach (var name in new[] { "teacher", "mila", "ivan", "oleg" })
        {
            var other = api.SignIn(name);
            Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync(command, input)).StatusCode);
        }

        var reviewer = api.SignIn("vera");
        var card = await (await reviewer.GetAsync(url)).ReadAsync<ReviewCard>();
        Assert.Equal(cycle.Criteria, card.Criteria);
        Assert.Equal(orbit.ReviewVersionId, card.ReviewVersion.Id);
        Assert.True(card.ReviewVersion.IsReviewVersion);
        Assert.Equal(Submission.Pdf, await reviewer.GetByteArrayAsync(Submission.FileUrl(card.ReviewVersion.Id)));
        Assert.Empty(card.Remarks);
        Assert.Null(card.CompletedAt);
        Assert.Null(card.NoRemarks);
        Assert.Equal(ReviewState.Open, card.Entry.ReviewState);
        Assert.Contains(AllowedAction.CompleteReview, card.Entry.AllowedActions);
        Assert.Null(card.Entry.AssignmentReason);
        var stale = await reviewer.PostAsJsonAsync(command, new CompleteReviewInput(orbit.Version - 1));
        var conflict = await stale.ReadAsync<JsonElement>(HttpStatusCode.Conflict);
        Assert.Equal("VERSION_CONFLICT", conflict.GetProperty("code").GetString());
        Assert.Equal(orbit.Version, conflict.GetProperty("currentVersion").GetInt32());

        var responses = await Task.WhenAll(reviewer.PostAsJsonAsync(command, input),
            reviewer.PostAsJsonAsync(command, input));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
        var completed = await Assert.Single(responses, r => r.IsSuccessStatusCode).ReadAsync<ReviewCard>();
        Assert.True(completed.NoRemarks);
        Assert.NotNull(completed.CompletedAt);
        Assert.Equal(orbit.Version + 1, completed.Entry.Version);
        Assert.Equal(ReviewState.CompletedWithoutRemarks, completed.Entry.ReviewState);
        Assert.DoesNotContain(AllowedAction.CompleteReview, completed.Entry.AllowedActions);
        var repeat = await reviewer.PostAsJsonAsync(command, new CompleteReviewInput(completed.Entry.Version));
        Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);

        await using var db = database.Open();
        var completion = await db.ReviewCompletions.SingleAsync();
        var assignment = await db.ReviewerAssignments.SingleAsync(a => a.ReviewEntryId == orbit.Id);
        Assert.Equal(assignment.Id, completion.ReviewerAssignmentId);
        Assert.Equal(orbit.ReviewVersionId, completion.WorkVersionId);
        Assert.True(completion.NoRemarks);
        var audit = await db.AuditLog.SingleAsync(a => a.Action == "completeReview");
        Assert.Equal(assignment.ReviewerId, audit.ActorId);
        Assert.Equal(orbit.Id, audit.EntityId);
    }

    [Fact]
    public async Task ExpiredDeadlineAndEndedAssignmentPreventCompletion()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var reviewer = api.SignIn("vera");
        var url = $"{Submission.Card(orbit.Id)}/review";
        var input = new CompleteReviewInput(orbit.Version);
        await using var db = database.Open();
        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.ReviewDueAt, DateTimeOffset.UtcNow));
        var card = await (await reviewer.GetAsync(url)).ReadAsync<ReviewCard>();
        Assert.DoesNotContain(AllowedAction.CompleteReview, card.Entry.AllowedActions);
        var expired = await reviewer.PostAsJsonAsync($"{url}/complete", input);
        var error = await expired.ReadAsync<JsonElement>(HttpStatusCode.Conflict);
        Assert.Equal("DEADLINE_EXPIRED", error.GetProperty("code").GetString());

        await db.ReviewerAssignments.Where(a => a.ReviewEntryId == orbit.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.EndedAt, DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.NotFound, (await reviewer.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.PostAsJsonAsync($"{url}/complete", input)).StatusCode);
        Assert.False(await db.ReviewCompletions.AnyAsync());
        Assert.False(await db.AuditLog.AnyAsync(a => a.Action == "completeReview"));
        Assert.Equal(orbit.Version, (await db.ReviewEntries.SingleAsync(e => e.Id == orbit.Id)).Version);
    }
}
