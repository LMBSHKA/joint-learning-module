using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Models.Exceptions;
using Tests.Support;

namespace Tests.Api;

public class HostTests
{
    [Fact]
    public async Task CanStartApiWithoutExternalServices()
    {
        await using var api = await ApiHost.StartAsync();
        var document = await api.Client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        Assert.True(document.TryGetProperty("paths", out _));
        var error = document.GetProperty("components").GetProperty("schemas").GetProperty("ApiError");
        Assert.Equal("VALIDATION_ERROR", error.GetProperty("examples")[0].GetProperty("code").GetString());
        var scalar = await api.Client.GetStringAsync("/scalar");
        Assert.True(scalar.Contains("openapi/v1.json"), scalar);
        Assert.DoesNotContain("src=\"https://", scalar);
    }

    [Fact]
    public async Task ProductionHidesDocumentation()
    {
        await using var api = await ApiHost.StartAsync("Production");
        Assert.Equal(HttpStatusCode.NotFound, (await api.Client.GetAsync("/scalar")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.Client.GetAsync("/openapi/v1.json")).StatusCode);
    }

    [Fact]
    public async Task ErrorsShowFieldsAndHideServerDetails()
    {
        await using var api = await ApiHost.StartAsync(configure: app =>
        {
            app.MapGet("/invalid", () => { throw DomainException.Invalid(new() { ["title"] = ["Ошибка"] }); });
            app.MapGet("/failure", () => { throw new Exception("INTERNAL_DETAIL"); });
        });

        var invalid = await api.Client.GetAsync("/invalid");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var body = await invalid.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("errors").TryGetProperty("title", out _));
        Assert.False(string.IsNullOrEmpty(body.GetProperty("traceId").GetString()));

        var failed = await api.Client.GetAsync("/failure");
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        var text = await failed.Content.ReadAsStringAsync();
        Assert.Contains("TEMPORARY_FAILURE", text);
        Assert.DoesNotContain("INTERNAL_DETAIL", text);
    }
}
