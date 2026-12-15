namespace Models;

public class AuditEntry
{
    public Guid Id { get; set; }
    public Guid CourseId { get; set; }
    public Guid? ActorId { get; set; }
    public required string EntityType { get; set; }
    public Guid EntityId { get; set; }
    public required string Action { get; set; }
    public string? FromState { get; set; }
    public string? ToState { get; set; }
    public string? Reason { get; set; }
    public required string Changes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public interface IVersioned
{
    int Version { get; set; }
}
