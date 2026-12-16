using Models.Interfaces;

namespace Models.Entities;

public class User : IEntity
{
    public Guid Id { get; set; }
    public required string Subject { get; set; }
    public required string DisplayName { get; set; }
    public bool Active { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
}
