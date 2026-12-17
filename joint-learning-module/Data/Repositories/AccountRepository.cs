using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;

namespace Data.Repositories;

public sealed class AccountRepository(ReviewDb db) : IAccountRepository
{
    public Task<LocalAccount?> FindAsync(string email, CancellationToken ct) =>
        db.LocalAccounts.AsNoTracking().Include(a => a.User)
            .SingleOrDefaultAsync(a => a.NormalizedEmail == email, ct);

    public async Task<bool> RegisterAsync(LocalAccount account, AuthSession session, CancellationToken ct)
    {
        db.LocalAccounts.Add(account);
        try
        {
            await AddSessionAsync(session, ct);
            return true;
        }
        catch (DbUpdateException)
        {
            // The unique index also covers concurrent registrations of the same address.
            if (await db.LocalAccounts.AnyAsync(a => a.NormalizedEmail == account.NormalizedEmail, ct))
                return false;
            throw;
        }
    }

    public async Task AddSessionAsync(AuthSession session, CancellationToken ct)
    {
        db.AuthSessions.Add(session);
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> IsActiveAsync(Guid sessionId, string subject, DateTimeOffset now, CancellationToken ct)
    {
        var expiry = await db.AuthSessions.Where(s => s.Id == sessionId && s.RevokedAt == null &&
            s.Account.User.Subject == subject && s.Account.User.Active)
            .Select(s => (DateTimeOffset?)s.ExpiresAt).SingleOrDefaultAsync(ct);
        return expiry > now;
    }

    public Task<AuthSession?> FindSessionAsync(string hash, CancellationToken ct) =>
        Current(hash).AsNoTracking().Include(s => s.Account.User).SingleOrDefaultAsync(ct);

    public async Task<bool> RotateAsync(string hash, string replacement, CancellationToken ct) =>
        await Current(hash).ExecuteUpdateAsync(set => set.SetProperty(s => s.RefreshHash, replacement), ct) == 1;

    public async Task<bool> RevokeAsync(string hash, DateTimeOffset now, CancellationToken ct) =>
        await Current(hash).ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, now), ct) == 1;

    private IQueryable<AuthSession> Current(string hash) =>
        db.AuthSessions.Where(s => s.RefreshHash == hash && s.RevokedAt == null && s.Account.User.Active);
}
