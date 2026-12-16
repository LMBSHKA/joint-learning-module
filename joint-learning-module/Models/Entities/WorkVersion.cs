using Models.Interfaces;

namespace Models.Entities;

public class WorkVersion : IEntity
{
    public Guid Id { get; init; }
    public Guid ReviewEntryId { get; init; }
    public int Number { get; init; }
    public Guid ArtifactId { get; init; }
    public Artifact Artifact { get; init; } = null!;
    public Guid AuthorId { get; init; }
    public User Author { get; init; } = null!;
    public DateTimeOffset SubmittedAt { get; init; }

    // The operation is submitVersion. Entry, artifact and expected version identify its original request.
    public Guid IdempotencyKey { get; init; }
    public int ExpectedVersion { get; init; }
}
