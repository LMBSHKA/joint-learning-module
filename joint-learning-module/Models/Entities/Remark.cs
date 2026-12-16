using Models.Enums;
using Models.Interfaces;

namespace Models.Entities;

public class Remark : IVersioned
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CycleId { get; init; }
    public Guid ReviewEntryId { get; init; }
    public Guid ReviewerAssignmentId { get; init; }
    public Guid WorkVersionId { get; init; }
    public Guid CriterionId { get; init; }
    public ReviewCriterion Criterion { get; init; } = null!;
    public Guid AuthorId { get; init; }
    public User Author { get; init; } = null!;
    public required string Problem { get; init; }
    public required string Justification { get; init; }
    public DateTimeOffset PublishedAt { get; init; }
    public RemarkState State { get; set; }
    public RemarkTask? Task { get; set; }
    public List<CorrectionAttempt> Attempts { get; } = [];
    public int Version { get; set; } = 1;
    public Guid IdempotencyKey { get; init; }
    public int ExpectedVersion { get; init; }
}
