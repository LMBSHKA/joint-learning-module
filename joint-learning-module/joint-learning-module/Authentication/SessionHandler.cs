using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Application.Interfaces.Repositories;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Review.Api.Authentication;

internal sealed class SessionHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    IConfiguration config, IWebHostEnvironment environment, TimeProvider clock, ICourseAccessService access,
    IAccessTokens tokens, IAccountRepository accounts)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Path.StartsWithSegments("/api/v1")
            || !AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var header)
            || !header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase)
            || header.Parameter is not { Length: >= 32 and <= 4096 } token)
            return AuthenticateResult.NoResult();

        string? subject = null;
        if (environment.IsDevelopment() && token.Length == 64 && token.All(char.IsAsciiHexDigit))
            subject = DemoSubject(token);
        else if (await tokens.ValidateAsync(token) is { } jwt &&
            await accounts.IsActiveAsync(jwt.SessionId, jwt.Subject, clock.GetUtcNow(), Context.RequestAborted))
            subject = jwt.Subject;

        if (subject == null || !await access.AuthenticateAsync(subject, Context.RequestAborted))
            return AuthenticateResult.Fail("Недействительная сессия.");

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, subject)], Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    private string? DemoSubject(string token)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        var session = config.GetSection($"Sessions:{hash}");
        var subject = session["Subject"];
        return subject?.StartsWith("demo:", StringComparison.Ordinal) == true
            && DateTimeOffset.TryParse(session["ExpiresAt"], CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var expiresAt)
            && expiresAt > clock.GetUtcNow() ? subject : null;
    }
}
