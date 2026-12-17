using Application.DTO.Auth;
using Application.Interfaces.Services;
using Application.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Review.Api.Authentication;

namespace Review.Api.Controllers;

[ApiController, AllowAnonymous, Route("api/v1/auth"), Tags("Вход и регистрация")]
[EnableRateLimiting("auth"), RequestSizeLimit(8192), Consumes("application/json")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthController(IAuthService auth, IAccessTokens tokens, IHostEnvironment environment) : ControllerBase
{
    private const string Cookie = "jl_refresh";

    [HttpPost("register", Name = "register")]
    [ProducesResponseType<AuthResponse>(201)]
    public async Task<ActionResult<AuthResponse>> Register(RegisterInput input, CancellationToken ct) =>
        StatusCode(201, Issue(await auth.RegisterAsync(input, ct)));

    [HttpPost("login", Name = "login")]
    public async Task<AuthResponse> Login(LoginInput input, CancellationToken ct) =>
        Issue(await auth.LoginAsync(input, ct));

    [HttpPost("refresh", Name = "refresh")]
    public async Task<AuthResponse> Refresh(SessionInput input, CancellationToken ct) =>
        Issue(await auth.RefreshAsync(Request.Cookies[Cookie], ct));

    [HttpPost("logout", Name = "logout")]
    [ProducesResponseType(204)]
    public async Task<IActionResult> Logout(SessionInput input, CancellationToken ct)
    {
        await auth.LogoutAsync(Request.Cookies[Cookie], ct);
        Response.Cookies.Delete(Cookie, CookieSettings());
        return NoContent();
    }

    private AuthResponse Issue(SessionGrant grant)
    {
        var response = tokens.Issue(grant);
        var options = CookieSettings();
        options.Expires = grant.ExpiresAt;
        Response.Cookies.Append(Cookie, grant.RefreshToken, options);
        return response;
    }

    private CookieOptions CookieSettings() => new()
    {
        HttpOnly = true,
        Secure = !environment.IsDevelopment() || Request.IsHttps,
        SameSite = SameSiteMode.Strict,
        Path = "/api/v1/auth"
    };
}
