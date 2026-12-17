using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Application.DTO.Auth;
using Application.DTO.Courses;
using Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Review.Api;
using Tests.Support;

namespace Tests.Api;

public class AuthTests
{
    private const string Register = "/api/v1/auth/register";
    private const string Login = "/api/v1/auth/login";
    private const string Refresh = "/api/v1/auth/refresh";
    private const string Logout = "/api/v1/auth/logout";
    private const string Profile = "/api/v1/me";
    private static readonly RegisterInput Account = new(" User@Example.org ", "пароль для проверки", " Юлия ");

    private static string Cookie(HttpResponseMessage response)
    {
        var header = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("jl_refresh=", header);
        Assert.Contains("path=/api/v1/auth", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", header, StringComparison.OrdinalIgnoreCase);
        return header.Split(';')[0];
    }

    private static HttpClient NewClient(ApiHost api, string cookie)
    {
        var client = new HttpClient(new HttpClientHandler { UseCookies = false }) { BaseAddress = api.Client.BaseAddress };
        client.DefaultRequestHeaders.Add("Cookie", cookie);
        return client;
    }

    private static void Bearer(HttpClient client, string value) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", value);

    [Fact]
    public async Task ProductionRegistrationCreatesAnIndependentIdentityWithoutRoles()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync("Production", database: database);
        var client = api.Client;
        var response = await client.PostAsJsonAsync(Register, Account);
        var grant = await response.ReadAsync<AuthResponse>(HttpStatusCode.Created);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("Bearer", grant.TokenType);
        Assert.InRange(grant.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(9), DateTimeOffset.UtcNow.AddMinutes(10));
        var refresh = Cookie(response).Split('=')[1];
        Assert.Contains("secure", response.Headers.GetValues("Set-Cookie").Single(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(refresh, await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Profile)).StatusCode);

        Bearer(client, grant.AccessToken);
        var me = await (await client.GetAsync(Profile)).ReadAsync<Me>();
        Assert.Equal("Юлия", me.User.DisplayName);
        Assert.Empty(me.Courses);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Workflow.Assignment)).StatusCode);
        await using var db = database.Open();
        var account = await db.LocalAccounts.Include(a => a.User).SingleAsync();
        Assert.Equal(me.User.Id, account.UserId);
        Assert.Equal($"local:{me.User.Id:N}", account.User.Subject);
        Assert.Equal("user@example.org", account.NormalizedEmail);
        Assert.DoesNotContain(Account.Password, account.PasswordHash);
        var session = await db.AuthSessions.SingleAsync();
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(refresh))), session.RefreshHash);
        var login = await (await client.PostAsJsonAsync(Login, new LoginInput(account.NormalizedEmail, Account.Password)))
            .ReadAsync<AuthResponse>();
        Assert.NotEqual(grant.AccessToken, login.AccessToken);
        Bearer(client, login.AccessToken);
        Assert.Equal(me.User, (await (await client.GetAsync(Profile)).ReadAsync<Me>()).User);
    }

    [Fact]
    public async Task DuplicateRegistrationsCannotCreateExtraUsersOrSessions()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var results = await Task.WhenAll(api.Client.PostAsJsonAsync(Register, Account),
            api.Client.PostAsJsonAsync(Register, Account with { Email = "user@EXAMPLE.org" }));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        var conflict = Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.False(conflict.Headers.Contains("Set-Cookie"));
        await using var db = database.Open();
        Assert.Equal(6, await db.Users.CountAsync());
        Assert.Equal(1, await db.LocalAccounts.CountAsync());
        Assert.Equal(1, await db.AuthSessions.CountAsync());
    }

    [Fact]
    public async Task OnlyOneConcurrentRefreshCanRotateAndLogoutRevokesItsEntireSession()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var created = await api.Client.PostAsJsonAsync(Register, Account);
        var first = await created.ReadAsync<AuthResponse>(HttpStatusCode.Created);
        using var a = NewClient(api, Cookie(created));
        using var b = NewClient(api, Cookie(created));
        var ownLogin = await (await api.Client.PostAsJsonAsync(Login, new LoginInput(Account.Email, Account.Password)))
            .ReadAsync<AuthResponse>();
        var attempts = await Task.WhenAll(a.PostAsJsonAsync(Refresh, new { }), b.PostAsJsonAsync(Refresh, new { }));
        var rotated = Assert.Single(attempts, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(attempts, r => r.StatusCode == HttpStatusCode.Unauthorized);
        Assert.NotEqual(Cookie(created), Cookie(rotated));
        var second = await rotated.ReadAsync<AuthResponse>();
        Assert.NotEqual(first.AccessToken, second.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.PostAsJsonAsync(Refresh, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.PostAsJsonAsync(Logout, new { })).StatusCode);
        using var current = NewClient(api, Cookie(rotated));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType,
            (await current.PostAsync(Logout, new StringContent("{}"))).StatusCode);
        Bearer(current, second.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await current.GetAsync(Profile)).StatusCode);
        var logout = await current.PostAsJsonAsync(Logout, new { });
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal("jl_refresh=", Cookie(logout));
        Assert.Equal(HttpStatusCode.Unauthorized, (await current.PostAsJsonAsync(Refresh, new { })).StatusCode);
        foreach (var token in new[] { first, second })
        {
            Bearer(current, token.AccessToken);
            Assert.Equal(HttpStatusCode.Unauthorized, (await current.GetAsync(Profile)).StatusCode);
        }
        Bearer(current, ownLogin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await current.GetAsync(Profile)).StatusCode);
    }

    [Fact]
    public async Task BadCredentialsAndInactiveUsersHaveTheSameLoginError()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.Client;
        var grant = await (await client.PostAsJsonAsync(Register, Account)).ReadAsync<AuthResponse>(HttpStatusCode.Created);
        async Task<string?> Error(LoginInput input)
        {
            var response = await client.PostAsJsonAsync(Login, input);
            var error = await response.ReadAsync<JsonElement>(HttpStatusCode.Unauthorized);
            Assert.Equal("INVALID_CREDENTIALS", error.GetProperty("code").GetString());
            Assert.False(response.Headers.Contains("Set-Cookie"));
            return error.GetProperty("message").GetString();
        }

        var unknown = await Error(new("other@example.org", Account.Password));
        Assert.Equal(unknown, await Error(new(Account.Email, Account.Password + "!")));
        await using var db = database.Open();
        var account = await db.LocalAccounts.Include(a => a.User).SingleAsync();
        account.User.Active = false;
        await db.SaveChangesAsync();
        Assert.Equal(unknown, await Error(new(Account.Email, Account.Password)));
        Bearer(client, grant.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Profile)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync(Refresh, new { })).StatusCode);
    }

    [Fact]
    public async Task InvalidInputAndRateLimitsProtectRegistrationAndLogin()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.Client;
        foreach (var input in new[]
        {
            Account with { Email = "invalid" }, Account with { Password = "short" },
            Account with { Password = new string('a', 129) }, Account with { Email = "other@example.org", DisplayName = " " }
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Register, input)).StatusCode);
        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.BadRequest,
                (await client.PostAsJsonAsync(Register, Account with { DisplayName = new string('x', 101) })).StatusCode);
        var blocked = await client.PostAsJsonAsync(Login, new LoginInput("user@example.org", Account.Password));
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
    }

    [Fact]
    public async Task LoginQuotaCannotPreventRefreshAndNeitherQuotaPreventsLogout()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.Client;
        using var created = await client.PostAsJsonAsync(Register, Account);
        var first = await created.ReadAsync<AuthResponse>(HttpStatusCode.Created);

        async Task ExhaustAsync(string route)
        {
            for (var i = 0; i < 120; i++)
            {
                using var response = await client.PostAsJsonAsync(route, new[] { "invalid" });
                Assert.Equal(i == 119 ? HttpStatusCode.TooManyRequests : HttpStatusCode.BadRequest, response.StatusCode);
            }
        }

        // Registration and the successful refresh each consume the first request in their own window.
        await ExhaustAsync(Login);
        using var rotated = await client.PostAsJsonAsync(Refresh, new { });
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        await ExhaustAsync(Refresh);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync(Logout, new { })).StatusCode);
        Bearer(client, first.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Profile)).StatusCode);
    }

    [Theory]
    [InlineData(-100)]
    [InlineData(0)]
    [InlineData(100)]
    public async Task RotationAtJwtExpiryRejectsTheRequestWithoutSettingACookie(int offsetMilliseconds)
    {
        await using var database = await TestDatabase.CreateAsync();
        var clock = new SessionClock();
        var interceptor = new RotationDelay(clock, offsetMilliseconds);
        await using var api = await ApiHost.StartAsync(database: database, configureServices: services =>
        {
            services.AddSingleton<TimeProvider>(clock);
            services.AddDbContext<ReviewDb>(options => options.AddInterceptors(interceptor));
        });
        using var created = await api.Client.PostAsJsonAsync(Register, Account);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var response = await api.Client.PostAsJsonAsync(Refresh, new { });
        var error = await response.ReadAsync<JsonElement>(HttpStatusCode.Unauthorized);
        Assert.Equal("SESSION_EXPIRED", error.GetProperty("code").GetString());
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.False(error.TryGetProperty("accessToken", out _));
    }

    private sealed class SessionClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } =
            DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).AddMilliseconds(500);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class RotationDelay(SessionClock clock, int offsetMilliseconds) : DbCommandInterceptor
    {
        public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            int result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("UPDATE", StringComparison.Ordinal) &&
                command.CommandText.Contains("auth_sessions"))
                clock.Now = clock.Now.AddDays(14).AddMilliseconds(offsetMilliseconds);
            return ValueTask.FromResult(result);
        }
    }

    [Fact]
    public async Task SigningKeyIsRequiredInProduction()
    {
        var builder = Program.CreateBuilder(["--environment", "Production", "--urls", "http://127.0.0.1:0"]);
        builder.Configuration["Auth:SigningKey"] = "";
        await using var app = Program.Build(builder);
        await Assert.ThrowsAsync<OptionsValidationException>(() => app.StartAsync());
    }

    [Fact]
    public async Task JwtRequiresCorrectSignatureIssuerAudienceSessionOwnerAndLifetime()
    {
        await using var database = await TestDatabase.CreateAsync();
        var key = RandomNumberGenerator.GetBytes(32);
        await using var api = await ApiHost.StartAsync(database: database,
            configure: app => app.Configuration["Auth:SigningKey"] = Convert.ToBase64String(key));
        var client = api.Client;
        var grant = await (await client.PostAsJsonAsync(Register, Account)).ReadAsync<AuthResponse>(HttpStatusCode.Created);
        var handler = new JsonWebTokenHandler();
        var original = handler.ReadJsonWebToken(grant.AccessToken);
        var now = DateTime.UtcNow;
        string Token(byte[] secret, string? issuer = null, string? audience = null, string? subject = null, bool expired = false) =>
            handler.CreateToken(new SecurityTokenDescriptor
            {
                Issuer = issuer ?? original.Issuer, Audience = audience ?? original.Audiences.Single(),
                SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(secret), SecurityAlgorithms.HmacSha256),
                NotBefore = now.AddMinutes(-2), Expires = expired ? now.AddMinutes(-1) : now.AddMinutes(10),
                Claims = new Dictionary<string, object>
                {
                    ["sub"] = subject ?? original.Subject, ["sid"] = original.GetClaim("sid").Value
                }
            });
        Bearer(client, Token(key));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Profile)).StatusCode);
        foreach (var token in new[]
        {
            Token(RandomNumberGenerator.GetBytes(32)), Token(key, issuer: "other"), Token(key, audience: "other"),
            Token(key, expired: true), Token(key, subject: "demo:teacher")
        })
        {
            Bearer(client, token);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Profile)).StatusCode);
        }
    }
}
