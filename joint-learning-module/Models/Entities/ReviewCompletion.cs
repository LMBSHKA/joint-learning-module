using Models.Interfaces;

namespace Models.Entities;

public class ReviewCompletion : IEntity
{
    public Guid Id { get; init; }
    public Guid ReviewEntryId { get; init; }
    public Guid ReviewerAssignmentId { get; init; }
    public Guid WorkVersionId { get; init; }
    public bool NoRemarks { get; init; }
    public int RemarkCount { get; init; }
    public DateTimeOffset CompletedAt { get; init; }
}
