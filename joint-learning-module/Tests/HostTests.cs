using System.Net.Http.Json;
using System.Text.Json;

namespace Tests;

public class HostTests
{
    [Fact]
    public async Task CanStartApiWithoutExternalServices()
    {
        await using var api = await ApiHost.StartAsync();
        var document = await api.Client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        Assert.True(document.TryGetProperty("paths", out _));
    }
}
