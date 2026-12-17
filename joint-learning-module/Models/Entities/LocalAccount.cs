namespace Models.Entities;

public class LocalAccount
{
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public required string NormalizedEmail { get; set; }
    public required string PasswordHash { get; set; }
}
