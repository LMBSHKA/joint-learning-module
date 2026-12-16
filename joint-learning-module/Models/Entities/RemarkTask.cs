using Models.Interfaces;

namespace Models.Entities;

public class RemarkTask : IEntity
{
    public Guid Id { get; init; }
    public Guid RemarkId { get; init; }
    public Guid AssigneeId { get; set; }
    public User Assignee { get; set; } = null!;
    public DateTimeOffset DueAt { get; set; }
    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
