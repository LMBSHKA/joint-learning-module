namespace Models;

public class ReviewEntry : IVersioned
{
    public Guid Id { get; set; }
    public Guid CycleId { get; set; }
    public ReviewCycle Cycle { get; set; } = null!;
    public Guid TeamId { get; set; }
    public Team Team { get; set; } = null!;
    public Guid CoordinatorId { get; set; }
    public User Coordinator { get; set; } = null!;
    public int Version { get; set; } = 1;
    public List<ReviewerAssignment> Assignments { get; } = [];
}

public class ReviewerAssignment
{
    public Guid Id { get; set; }
    public Guid ReviewEntryId { get; set; }
    public Guid ReviewerId { get; set; }
    public User Reviewer { get; set; } = null!;
    public DateTimeOffset AssignedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public required string Reason { get; set; }
}
