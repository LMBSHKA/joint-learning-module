using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Application.Interfaces.Storage;
using Data;
using Data.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Review.Api;

namespace Tests.Support;

internal sealed class ApiHost(WebApplication app, DirectoryInfo pdfDirectory) : IAsyncDisposable
{
    public string PdfDirectory => pdfDirectory.FullName;
    public HttpClient Client { get; } = new() { BaseAddress = new Uri(app.Urls.Single()) };

    public static async Task<ApiHost> StartAsync(string environment = "Development",
        Action<WebApplication>? configure = null, TestDatabase? database = null, bool? documentation = null,
        Action<IServiceCollection>? configureServices = null)
    {
        var builder = Program.CreateBuilder(["--environment", environment, "--urls", "http://127.0.0.1:0"]);
        builder.Logging.ClearProviders();
        builder.Configuration["Auth:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        if (documentation.HasValue)
            builder.Configuration["Documentation:Enabled"] = documentation.Value.ToString();
        if (database != null)
        {
            builder.Services.RemoveAll<IDbContextOptionsConfiguration<ReviewDb>>();
            builder.Services.AddDbContext<ReviewDb>(database.Configure);
        }
        var pdf = Directory.CreateTempSubdirectory("review-test-");
        builder.Services.AddSingleton<IPdfStore>(new PdfStore(pdf.FullName));
        configureServices?.Invoke(builder.Services);
        var app = Program.Build(builder);
        configure?.Invoke(app);
        await app.StartAsync();
        return new ApiHost(app, pdf);
    }

    public HttpClient SignIn(string name, bool expired = false) => SignIn(Client, name, expired);

    public HttpClient CreateClient(string name) =>
        SignIn(new HttpClient { BaseAddress = Client.BaseAddress }, name, expired: false);

    private HttpClient SignIn(HttpClient client, string name, bool expired)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        app.Configuration[$"Sessions:{digest}:Subject"] = $"demo:{name}";
        app.Configuration[$"Sessions:{digest}:ExpiresAt"] = DateTimeOffset.UtcNow.AddHours(expired ? -1 : 1).ToString("O");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await app.DisposeAsync();
        pdfDirectory.Delete(recursive: true);
    }
}
