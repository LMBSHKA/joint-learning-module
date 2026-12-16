using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.DTO.Cycles;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class DraftTests
{
    [Fact]
    public async Task TeacherCanUpdateAndReopenDraftButCannotOverwriteNewerSettings()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        var draft = await client.CreateAsync();
        Assert.Equal(CycleState.Draft, draft.Cycle.State);
        Assert.Equal("Полнота", draft.Criteria[0].Title);
        Assert.Null(draft.Criteria[0].Description);
        Assert.Empty(draft.Entries);
        var url = $"{Workflow.Cycle(draft.Cycle.Id)}/settings";
        var changes = new UpdateSettings(1, draft.Deadlines, [new CriterionInput(1, "Анализ")]);
        var updated = await (await client.PutAsJsonAsync(url, changes)).ReadAsync<Settings>();
        Assert.Equal(2, updated.Cycle.Version);
        var reopened = await (await client.GetAsync(url)).ReadAsync<Settings>();
        Assert.Equal("Анализ", Assert.Single(reopened.Criteria).Title);
        var assignment = await client.GetFromJsonAsync<JsonElement>(Workflow.Assignment);
        Assert.Equal(draft.Cycle.Id, assignment.GetProperty("cycle").GetProperty("id").GetGuid());

        var stale = await (await client.PutAsJsonAsync(url, changes)).ReadAsync<JsonElement>(HttpStatusCode.Conflict);
        Assert.Equal("VERSION_CONFLICT", stale.GetProperty("code").GetString());
        Assert.Equal(2, stale.GetProperty("currentVersion").GetInt32());

        Assert.Equal(HttpStatusCode.Forbidden, (await api.SignIn("oleg").GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Workflow.Create, Workflow.Input())).StatusCode);
        await using var db = database.Open();
        Assert.Equal(2, await db.AuditLog.CountAsync());
    }

    [Fact]
    public async Task ConcurrentCreationReturnsAccessibleExistingId()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        var requests = await Task.WhenAll(client.PostAsJsonAsync(Workflow.Create, Workflow.Input()),
            client.PostAsJsonAsync(Workflow.Create, Workflow.Input()));
        var created = await requests.Single(x => x.StatusCode == HttpStatusCode.Created)
            .ReadAsync<Settings>(HttpStatusCode.Created);
        var conflict = await requests.Single(x => x.StatusCode != HttpStatusCode.Created)
            .ReadAsync<JsonElement>(HttpStatusCode.Conflict);
        Assert.Equal("CYCLE_EXISTS", conflict.GetProperty("code").GetString());
        Assert.Equal(created.Cycle.Id, conflict.GetProperty("existingCycleId").GetGuid());

        await using var db = database.Open();
        Assert.Equal(1, await db.AuditLog.CountAsync());
        Assert.Equal(1, await db.ReviewCycles.CountAsync());
    }

    [Fact]
    public async Task InvalidCriteriaAndLocalTimeReturnFieldErrors()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        var input = Workflow.Input() with { Criteria = [new(1, "A"), new(1, "B")] };
        var duplicate = await (await client.PostAsJsonAsync(Workflow.Create, input))
            .ReadAsync<JsonElement>(HttpStatusCode.BadRequest);
        Assert.True(duplicate.GetProperty("errors").TryGetProperty("criteria[1].position", out _));

        var invalidTime = await (await client.PostAsJsonAsync(Workflow.Create, new
        {
            deadlines = new { submissionDueAt = "2028-07-26T14:00:00" }, input.Criteria
        })).ReadAsync<JsonElement>(HttpStatusCode.BadRequest);
        Assert.True(invalidTime.GetProperty("errors").TryGetProperty("deadlines.submissionDueAt", out _));
    }
}
