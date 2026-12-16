using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.DTO.Cycles;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class TransitionTests
{
    [Fact]
    public async Task InvalidDraftShowsAllBlockersAndRemainsEditable()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        var past = DateTimeOffset.UtcNow.AddDays(-1);
        var draft = await client.CreateAsync(new SettingsInput(new Deadlines(past, past, past), []));
        var url = Workflow.Cycle(draft.Cycle.Id);
        var check = await (await client.GetAsync($"{url}/readiness?action=start")).ReadAsync<Readiness>();
        Assert.False(check.CanProceed);
        Assert.Equal(5, check.Blockers.Length);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"{url}/readiness?action=unknown")).StatusCode);
        var blocked = await (await client.PostAsJsonAsync($"{url}/start", new StartInput(1)))
            .ReadAsync<JsonElement>(HttpStatusCode.Conflict);
        Assert.Equal("TRANSITION_BLOCKED", blocked.GetProperty("code").GetString());
        Assert.Equal(5, blocked.GetProperty("blockers").GetArrayLength());
        var saved = await (await client.GetAsync($"{url}/settings")).ReadAsync<Settings>();
        Assert.Equal(draft.Cycle, saved.Cycle);
        await using var db = database.Open();
        Assert.Equal(1, await db.AuditLog.CountAsync());
    }

    [Fact]
    public async Task StartRechecksMembershipAfterSuccessfulPreview()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        var draft = await client.AssignAsync(await client.CreateAsync(), database);
        var url = Workflow.Cycle(draft.Cycle.Id);
        var preview = await (await client.GetAsync($"{url}/readiness?action=start")).ReadAsync<Readiness>();
        Assert.True(preview.CanProceed);
        await using var db = database.Open();
        await db.Users.Where(u => u.Subject == "demo:oleg").ExecuteUpdateAsync(s => s.SetProperty(u => u.Active, false));
        var blocked = await client.PostAsJsonAsync($"{url}/start", new StartInput(2));
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Contains("INVALID_REVIEWER", await blocked.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OnlyTeacherCanOpenSubmissionOnce()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        var draft = await client.AssignAsync(await client.CreateAsync(), database);
        var url = Workflow.Cycle(draft.Cycle.Id);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await api.SignIn("mila").PostAsJsonAsync($"{url}/start", new StartInput(2))).StatusCode);
        var opened = await (await api.SignIn("teacher").PostAsJsonAsync($"{url}/start", new StartInput(2))).ReadAsync<Cycle>();
        Assert.Equal(CycleState.Submission, opened.State);
        Assert.Equal(3, opened.Version);
        Assert.Equal(2, opened.Counts.Teams);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"{url}/start", new StartInput(2))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"{url}/start", new StartInput(3))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client.PutAsJsonAsync($"{url}/entries", new UpdateEntries(3, []))).StatusCode);

        await using var db = database.Open();
        Assert.Equal(2, await db.ReviewEntries.CountAsync());
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "start"));
    }
}
