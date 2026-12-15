using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;
using Review.Api;

namespace Tests;

internal sealed class ApiHost(WebApplication app) : IAsyncDisposable
{
    public HttpClient Client { get; } = new() { BaseAddress = new Uri(app.Urls.Single()) };

    public static async Task<ApiHost> StartAsync(string environment = "Development",
        Action<WebApplication>? configure = null)
    {
        var builder = Program.CreateBuilder(["--environment", environment, "--urls", "http://127.0.0.1:0"]);
        builder.Logging.ClearProviders();
        var app = Program.Build(builder);
        configure?.Invoke(app);
        await app.StartAsync();
        return new ApiHost(app);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await app.DisposeAsync();
    }
}
