using Models.Enums;
using Models.Interfaces;

namespace Models.Entities;

public class CorrectionAttempt : IEntity
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid RemarkId { get; init; }
    public Guid ReviewEntryId { get; init; }
    public Guid WorkVersionId { get; init; }
    public Guid AuthorId { get; init; }
    public User Author { get; init; } = null!;
    public required string Location { get; init; }
    public DateTimeOffset SubmittedAt { get; init; }
    public Guid IdempotencyKey { get; init; }
    public int ExpectedVersion { get; init; }
    public AttemptState State { get; set; }
    public Guid? ReviewerAssignmentId { get; set; }
    public ReviewerAssignment? ReviewerAssignment { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? ReturnReason { get; set; }
}
