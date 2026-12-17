using Models.Enums;
using Models.Interfaces;

namespace Models.Entities;

public class ReviewException : IEntity
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CycleId { get; init; }
    public Guid ReviewEntryId { get; init; }
    public IssueTarget TargetType { get; init; }
    public Guid TargetId { get; init; }
    public Guid? RemarkId { get; init; }
    public required string Reason { get; init; }
    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
