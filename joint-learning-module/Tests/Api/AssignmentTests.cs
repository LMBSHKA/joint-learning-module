using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.DTO.Cycles;
using Application.DTO.Teams;
using Microsoft.EntityFrameworkCore;
using Tests.Support;

namespace Tests.Api;

public class AssignmentTests
{
    [Fact]
    public async Task DirectoryShowsOnlyActiveCandidatesAndExplainsAuthorRestriction()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        var draft = await client.CreateAsync();
        var url = $"/api/v1/courses/{draft.Course.Id}/teams";
        var teams = await (await client.GetAsync(url)).ReadAsync<TeamOptions>();
        Assert.Equal(2, teams.Teams.Length);
        Assert.Empty(teams.Coordinators);
        var orbit = teams.Teams.Single(t => t.Name == "Орбита");
        var candidates = await (await client.GetAsync($"{url}?authorTeamId={orbit.Id}")).ReadAsync<TeamOptions>();
        Assert.Equal(2, candidates.Coordinators.Length);
        var oleg = candidates.Reviewers.Single(r => r.User.DisplayName == "Олег Ким");
        Assert.False(oleg.Eligible);
        Assert.Equal("AUTHOR_TEAM", oleg.ReasonCode);
        Assert.Equal(2, candidates.Reviewers.Count(r => r.Eligible));
        Assert.Equal(HttpStatusCode.Forbidden, (await api.SignIn("oleg").GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task AssignmentsRejectSelfReviewAndReplaceDraftListAtomically()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        var draft = await client.CreateAsync();
        var url = $"{Workflow.Cycle(draft.Cycle.Id)}/entries";
        var input = await database.AssignmentsAsync();
        var orbit = input.Entries[0];
        var vector = input.Entries[1];
        var bad = orbit with { ReviewerId = vector.ReviewerId, CoordinatorId = vector.CoordinatorId };
        var error = await (await client.PutAsJsonAsync(url, new UpdateEntries(1, [bad, vector])))
            .ReadAsync<JsonElement>(HttpStatusCode.BadRequest);
        Assert.True(error.GetProperty("errors").TryGetProperty("entries[0].reviewerId", out _));
        Assert.True(error.GetProperty("errors").TryGetProperty("entries[0].coordinatorId", out _));

        var updated = await client.AssignAsync(draft, database);
        Assert.Equal(2, updated.Cycle.Version);
        Assert.Equal("Олег Ким", updated.Entries.Single(e => e.Team.Name == "Вектор").Reviewer!.DisplayName);
        Assert.All(updated.Entries, e => Assert.Equal("Взаимная проверка", e.AssignmentReason));
        var replacement = new UpdateEntries(2, [vector with { ReviewerId = orbit.CoordinatorId }]);
        var changed = await (await client.PutAsJsonAsync(url, replacement)).ReadAsync<Settings>();
        Assert.Equal("Мила Юдина", Assert.Single(changed.Entries).Reviewer!.DisplayName);
        await using var db = database.Open();
        Assert.Equal(1, await db.ReviewerAssignments.CountAsync(a => a.EndedAt == null));
        Assert.Equal(1, await db.ReviewerAssignments.CountAsync(a => a.EndedAt != null));

        await db.TeamMemberships.Where(m => m.UserId == orbit.CoordinatorId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.LeftAt, DateTimeOffset.UtcNow));
        var denied = await client.PutAsJsonAsync(url, replacement with { ExpectedVersion = 3 });
        Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
    }
}
