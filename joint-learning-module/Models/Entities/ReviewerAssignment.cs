using Models.Interfaces;

namespace Models.Entities;

public class ReviewerAssignment : IEntity
{
    public Guid Id { get; set; }
    public Guid ReviewEntryId { get; set; }
    public Guid ReviewerId { get; set; }
    public User Reviewer { get; set; } = null!;
    public DateTimeOffset AssignedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public required string Reason { get; set; }
    public ReviewCompletion? Completion { get; set; }
}
