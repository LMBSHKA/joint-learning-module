using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Review.Api.Authentication;

internal sealed class SessionHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder,
    IConfiguration config, IWebHostEnvironment environment, TimeProvider clock, ICourseAccessService access)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Path.StartsWithSegments("/api/v1")
            || !AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var header)
            || !header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase)
            || header.Parameter is not { Length: >= 32 } token)
            return AuthenticateResult.NoResult();

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        var session = config.GetSection($"Sessions:{hash}");
        var subject = session["Subject"];
        if (string.IsNullOrWhiteSpace(subject)
            || (!environment.IsDevelopment() && subject.StartsWith("demo:", StringComparison.Ordinal))
            || !DateTimeOffset.TryParse(session["ExpiresAt"], CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var expiresAt)
            || expiresAt <= clock.GetUtcNow()
            || !await access.AuthenticateAsync(subject, Context.RequestAborted))
            return AuthenticateResult.Fail("Недействительная сессия.");

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, subject)], Scheme.Name);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
        return AuthenticateResult.Success(ticket);
    }
}
