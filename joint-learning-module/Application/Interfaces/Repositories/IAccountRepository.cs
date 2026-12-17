using Models.Entities;

namespace Application.Interfaces.Repositories;

public interface IAccountRepository
{
    Task<LocalAccount?> FindAsync(string email, CancellationToken ct);
    Task<bool> RegisterAsync(LocalAccount account, AuthSession session, CancellationToken ct);
    Task AddSessionAsync(AuthSession session, CancellationToken ct);
    Task<bool> IsActiveAsync(Guid sessionId, string subject, DateTimeOffset now, CancellationToken ct);
    Task<AuthSession?> FindSessionAsync(string hash, CancellationToken ct);
    Task<bool> RotateAsync(string hash, string replacement, CancellationToken ct);
    Task<bool> RevokeAsync(string hash, DateTimeOffset now, CancellationToken ct);
}
