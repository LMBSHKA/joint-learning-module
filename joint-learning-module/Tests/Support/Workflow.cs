using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Application.DTO.Cycles;
using Data.Seeding;
using Microsoft.EntityFrameworkCore;

namespace Tests.Support;

internal static class Workflow
{
    internal static readonly string Assignment = $"/api/v1/assignments/{DemoData.AssignmentId}";
    internal static readonly string Create = $"{Assignment}/cycles";
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    internal static string Cycle(Guid id) => $"/api/v1/cycles/{id}";

    internal static SettingsInput Input()
    {
        var now = DateTimeOffset.UtcNow;
        return new SettingsInput(new Deadlines(now.AddDays(1), now.AddDays(2), now.AddDays(3)),
            [new(2, "Оформление"), new(1, " Полнота ")]);
    }

    internal static async Task<T> ReadAsync<T>(this HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    internal static async Task<UpdateEntries> AssignmentsAsync(this TestDatabase database, int version = 1)
    {
        await using var db = database.Open();
        var teams = await db.Teams.ToDictionaryAsync(t => t.Name, t => t.Id);
        var users = await db.Users.ToDictionaryAsync(u => u.Subject, u => u.Id);
        return new UpdateEntries(version,
        [
            new(teams["Орбита"], users["demo:mila"], users["demo:vera"], " Взаимная проверка "),
            new(teams["Вектор"], users["demo:ivan"], users["demo:oleg"], "Взаимная проверка")
        ]);
    }

    internal static async Task<Settings> AssignAsync(this HttpClient client, Settings draft, TestDatabase database)
    {
        var input = await database.AssignmentsAsync(draft.Cycle.Version);
        return await (await client.PutAsJsonAsync($"{Cycle(draft.Cycle.Id)}/entries", input)).ReadAsync<Settings>();
    }

    internal static async Task<Cycle> StartAsync(this HttpClient client, TestDatabase database)
    {
        var draft = await client.AssignAsync(await client.CreateAsync(), database);
        return await (await client.PostAsJsonAsync($"{Cycle(draft.Cycle.Id)}/start",
            new StartInput(draft.Cycle.Version))).ReadAsync<Cycle>();
    }

    internal static async Task<Cycle> OpenReviewAsync(this ApiHost api, TestDatabase database)
    {
        var started = await api.SignIn("teacher").StartAsync(database);
        foreach (var entry in started.Entries)
            await api.SignIn(entry.Team.Name == "Орбита" ? "mila" : "ivan").HandInAsync(entry);

        return await (await api.SignIn("teacher").PostAsJsonAsync($"{Cycle(started.Id)}/open-review",
            new OpenReviewInput(started.Version))).ReadAsync<Cycle>();
    }

    internal static async Task<Settings> CreateAsync(this HttpClient client, SettingsInput? input = null) =>
        await (await client.PostAsJsonAsync(Create, input ?? Input())).ReadAsync<Settings>(HttpStatusCode.Created);
}
