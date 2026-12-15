using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Application.Cycles;
using Data;

namespace Tests;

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

    internal static async Task<Settings> CreateAsync(this HttpClient client, SettingsInput? input = null) =>
        await (await client.PostAsJsonAsync(Create, input ?? Input())).ReadAsync<Settings>(HttpStatusCode.Created);
}
