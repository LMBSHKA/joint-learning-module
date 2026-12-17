using System.Security.Cryptography;
using System.Threading.RateLimiting;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Identity;
using Models.Entities;
using Models.Exceptions;

namespace Review.Api.Authentication;

internal sealed class CredentialProtection(IPasswordHasher<User> hasher) : ICredentialProtection, IDisposable
{
    private static readonly User Placeholder = new() { Subject = "", DisplayName = "" };
    private readonly string dummyHash = hasher.HashPassword(Placeholder, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
    private readonly PartitionedRateLimiter<string> attempts = PartitionedRateLimiter.Create<string, string>(email =>
        RateLimitPartition.GetFixedWindowLimiter(email, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10, Window = TimeSpan.FromMinutes(1)
        }));

    public void CheckLimit(string email)
    {
        using var lease = attempts.AttemptAcquire(email);
        if (!lease.IsAcquired)
            throw new DomainException("RATE_LIMITED", "Слишком много попыток. Повторите позже.");
    }

    public string Hash(User user, string password) => hasher.HashPassword(user, password);

    public bool Verify(LocalAccount? account, string password)
    {
        // Perform the same password derivation for unknown addresses.
        var result = hasher.VerifyHashedPassword(account?.User ?? Placeholder, account?.PasswordHash ?? dummyHash, password);
        return account != null && result != PasswordVerificationResult.Failed;
    }

    public void Dispose() => attempts.Dispose();
}
