using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Application.DTO.Auth;
using Application.Interfaces.Repositories;
using Application.Interfaces.Services;
using Application.Records;
using Models.Entities;
using Models.Exceptions;

namespace Application.Services.Auth;

public sealed class AuthService(IAccountRepository accounts, ICredentialProtection credentials, TimeProvider clock)
    : IAuthService
{
    public async Task<SessionGrant> RegisterAsync(RegisterInput input, CancellationToken ct)
    {
        var email = Validate(input.Email, input.Password);
        var name = input.DisplayName.Trim();
        if (name.Length is < 1 or > 100 || name.Any(char.IsControl))
            throw Invalid("displayName", "Укажите имя длиной от 1 до 100 символов.");

        var id = Guid.NewGuid();
        var user = new User
        {
            Id = id, Subject = $"local:{id:N}", DisplayName = name, CreatedAt = clock.GetUtcNow()
        };
        var account = new LocalAccount
        {
            User = user, UserId = id, NormalizedEmail = email, PasswordHash = credentials.Hash(user, input.Password)
        };
        var (session, grant) = CreateSession(user);
        if (await accounts.FindAsync(email, ct) != null || !await accounts.RegisterAsync(account, session, ct))
            throw new DomainException("REGISTRATION_CONFLICT", "Не удалось создать учётную запись.");
        return grant;
    }

    public async Task<SessionGrant> LoginAsync(LoginInput input, CancellationToken ct)
    {
        var email = Validate(input.Email, input.Password);
        var account = await accounts.FindAsync(email, ct);
        if (!credentials.Verify(account, input.Password) || account?.User.Active != true)
            throw new DomainException("INVALID_CREDENTIALS", "Неверная почта или пароль.");

        var (session, grant) = CreateSession(account.User);
        await accounts.AddSessionAsync(session, ct);
        return grant;
    }

    public async Task<SessionGrant> RefreshAsync(string? token, CancellationToken ct)
    {
        var session = await RequireSessionAsync(token, ct);
        var replacement = NewToken();
        if (!await accounts.RotateAsync(session.RefreshHash, Digest(replacement), ct))
            throw DomainException.SessionExpired();
        return new SessionGrant(session.Id, session.Account.User.Subject, replacement, session.ExpiresAt);
    }

    public async Task LogoutAsync(string? token, CancellationToken ct)
    {
        var session = await RequireSessionAsync(token, ct);
        if (!await accounts.RevokeAsync(session.RefreshHash, clock.GetUtcNow(), ct))
            throw DomainException.SessionExpired();
    }

    private async Task<AuthSession> RequireSessionAsync(string? token, CancellationToken ct)
    {
        if (token is not { Length: 64 } || !token.All(char.IsAsciiHexDigit))
            throw DomainException.SessionExpired();
        var session = await accounts.FindSessionAsync(Digest(token), ct);
        if (session == null || session.ExpiresAt <= clock.GetUtcNow().AddSeconds(1))
            throw DomainException.SessionExpired();
        return session;
    }

    private string Validate(string email, string password)
    {
        email = email.Trim().Normalize().ToLowerInvariant();
        if (email.Length > 254 || email.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)) ||
            !MailAddress.TryCreate(email, out var address) || address.Address != email ||
            !address.Host.Contains('.') || address.Host.EndsWith('.'))
            throw Invalid("email", "Укажите действительный адрес почты.");
        if (password.Length is < 12 or > 128 || string.IsNullOrWhiteSpace(password))
            throw Invalid("password", "Укажите пароль длиной от 12 до 128 символов.");

        credentials.CheckLimit(email);
        return email;
    }

    private (AuthSession, SessionGrant) CreateSession(User user)
    {
        var token = NewToken();
        var session = new AuthSession
        {
            Id = Guid.NewGuid(), UserId = user.Id, RefreshHash = Digest(token),
            ExpiresAt = clock.GetUtcNow().AddDays(14)
        };
        return (session, new SessionGrant(session.Id, user.Subject, token, session.ExpiresAt));
    }

    private static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static string Digest(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static DomainException Invalid(string field, string message) =>
        DomainException.Invalid(new Dictionary<string, string[]> { [field] = [message] });
}
