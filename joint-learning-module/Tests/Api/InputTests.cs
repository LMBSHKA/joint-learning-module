using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.DTO.Cycles;
using Microsoft.EntityFrameworkCore;
using Tests.Support;

namespace Tests.Api;

public class InputTests
{
    [Fact]
    public async Task DeadlinesRequireTimeAndExplicitOffset()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        foreach (var invalid in new[] { "2030-10-12", "2030-10-12T10:00:00", "2030-10-12T10:00:00+05" })
        {
            var body = new
            {
                deadlines = new { submissionDueAt = invalid, reviewDueAt = "2030-10-14T10:00:00Z", reworkDueAt = "2030-10-17T10:00:00Z" },
                Workflow.Input().Criteria
            };
            await AssertFieldAsync(await client.PostAsJsonAsync(Workflow.Create, body), "deadlines.submissionDueAt");
        }

        var valid = new
        {
            deadlines = new
            {
                submissionDueAt = "2030-10-12T10:00:00+05:00",
                reviewDueAt = "2030-10-14T10:00:00Z",
                reworkDueAt = "2030-10-17T10:00:00-03:00"
            },
            Workflow.Input().Criteria
        };
        var settings = await (await client.PostAsJsonAsync(Workflow.Create, valid)).ReadAsync<Settings>(HttpStatusCode.Created);
        Assert.Equal(5, settings.Deadlines.SubmissionDueAt.Hour);
        Assert.Equal(10, settings.Deadlines.ReviewDueAt.Hour);
        Assert.Equal(13, settings.Deadlines.ReworkDueAt.Hour);
    }

    [Fact]
    public async Task InvalidTextDoesNotPersistDraftAssignmentsOrAudit()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        var input = Workflow.Input();
        var invalid = new[]
        {
            (new CriterionInput(1, "x\0y"), "title"),
            (new CriterionInput(1, "x", "y\0z"), "description"),
            (new CriterionInput(1, "x", new string('x', 2001)), "description")
        };
        foreach (var (criterion, field) in invalid)
        {
            var body = input with { Criteria = [criterion] };
            await AssertFieldAsync(await client.PostAsJsonAsync(Workflow.Create, body), $"criteria[0].{field}");
        }
        await using var db = database.Open();
        Assert.False(await db.ReviewCycles.AnyAsync());
        Assert.False(await db.AuditLog.AnyAsync());

        var draft = await client.CreateAsync(input with { Criteria = [new(1, "A", new string('x', 2000))] });
        var url = Workflow.Cycle(draft.Cycle.Id);
        foreach (var (criterion, field) in invalid)
        {
            var update = new UpdateSettings(1, draft.Deadlines, [criterion]);
            await AssertFieldAsync(await client.PutAsJsonAsync($"{url}/settings", update), $"criteria[0].{field}");
        }
        var entries = await database.AssignmentsAsync();
        entries.Entries[0] = entries.Entries[0] with { Reason = "x\0y" };
        await AssertFieldAsync(await client.PutAsJsonAsync($"{url}/entries", entries), "entries[0].reason");
        Assert.Equal(1, (await db.ReviewCycles.SingleAsync()).Version);
        Assert.Equal("A", (await db.ReviewCriteria.SingleAsync()).Title);
        Assert.False(await db.ReviewEntries.AnyAsync());
        Assert.Equal(1, await db.AuditLog.CountAsync());
    }

    private static async Task AssertFieldAsync(HttpResponseMessage response, string field)
    {
        var body = await response.ReadAsync<JsonElement>(HttpStatusCode.BadRequest);
        Assert.Equal("VALIDATION_ERROR", body.GetProperty("code").GetString());
        Assert.True(body.GetProperty("errors").TryGetProperty(field, out _));
    }
}
