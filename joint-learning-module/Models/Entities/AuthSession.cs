using Models.Interfaces;

namespace Models.Entities;

public class AuthSession : IEntity
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public LocalAccount Account { get; set; } = null!;
    public required string RefreshHash { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}
