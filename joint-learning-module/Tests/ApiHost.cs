using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Review.Api;

namespace Tests;

internal sealed class ApiHost(WebApplication app) : IAsyncDisposable
{
    public HttpClient Client { get; } = new() { BaseAddress = new Uri(app.Urls.Single()) };

    public static async Task<ApiHost> StartAsync(string environment = "Development",
        Action<WebApplication>? configure = null, TestDatabase? database = null)
    {
        var builder = Program.CreateBuilder(["--environment", environment, "--urls", "http://127.0.0.1:0"]);
        builder.Logging.ClearProviders();
        if (database != null)
        {
            builder.Services.RemoveAll<IDbContextOptionsConfiguration<ReviewDb>>();
            builder.Services.AddDbContext<ReviewDb>(database.Configure);
        }
        var app = Program.Build(builder);
        configure?.Invoke(app);
        await app.StartAsync();
        return new ApiHost(app);
    }

    public HttpClient SignIn(string name, bool expired = false)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        app.Configuration[$"Sessions:{digest}:Subject"] = $"demo:{name}";
        app.Configuration[$"Sessions:{digest}:ExpiresAt"] = DateTimeOffset.UtcNow.AddHours(expired ? -1 : 1).ToString("O");
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return Client;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await app.DisposeAsync();
    }
}
