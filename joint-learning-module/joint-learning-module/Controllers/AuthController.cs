using Application.DTO.Auth;
using Application.Interfaces.Services;
using Application.Records;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Review.Api.Authentication;

namespace Review.Api.Controllers;

[ApiController, AllowAnonymous, Route("api/v1/auth"), Tags("Вход и регистрация")]
[RequestSizeLimit(8192), Consumes("application/json")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthController(IAuthService auth, IAccessTokens tokens, IHostEnvironment environment) : ControllerBase
{
    private const string Cookie = "jl_refresh";

    [HttpPost("register", Name = "register"), EnableRateLimiting("credentials")]
    [EndpointSummary("Зарегистрироваться в Joint Learning")]
    [EndpointDescription("Без Bearer. Замените данные примера своими. Новый пользователь получает accessToken на 10 минут и HttpOnly cookie jl_refresh на 14 дней. Доступ к курсам назначается отдельно. Используйте accessToken в Scalar без префикса Bearer для GET /api/v1/me.")]
    [ProducesResponseType<AuthResponse>(201)]
    public async Task<ActionResult<AuthResponse>> Register(RegisterInput input, CancellationToken ct) =>
        StatusCode(201, Issue(await auth.RegisterAsync(input, ct)));

    [HttpPost("login", Name = "login"), EnableRateLimiting("credentials")]
    [EndpointSummary("Войти по почте и паролю")]
    [EndpointDescription("Без Bearer. Адрес сравнивается без учёта регистра. Возвращает новый accessToken и устанавливает отдельную cookie jl_refresh. Регистрация и вход ограничены десятью попытками в минуту на адрес.")]
    public async Task<AuthResponse> Login(LoginInput input, CancellationToken ct) =>
        Issue(await auth.LoginAsync(input, ct));

    [HttpPost("refresh", Name = "refresh"), EnableRateLimiting("refresh")]
    [EndpointSummary("Обновить токен доступа")]
    [EndpointDescription("Отправьте JSON {} с cookie jl_refresh с того же сайта. Браузер заменит cookie автоматически. После ротации прежняя cookie недействительна. Исходный срок сессии не продлевается. Обновите Bearer значением accessToken из ответа.")]
    public async Task<AuthResponse> Refresh(SessionInput input, CancellationToken ct) =>
        Issue(await auth.RefreshAsync(Request.Cookies[Cookie], ct));

    [HttpPost("logout", Name = "logout")]
    [EndpointSummary("Завершить текущую сессию")]
    [EndpointDescription("Отправьте JSON {} с текущей cookie jl_refresh. Сервер отзывает все accessToken этой сессии и удаляет cookie. Другие сессии сохраняются.")]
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
