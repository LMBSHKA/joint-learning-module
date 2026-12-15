namespace Models;

public enum CycleState { Draft, Submission, Review, Rework, Completed, CompletedWithExceptions, Cancelled }

public class ReviewCycle : IVersioned
{
    public Guid Id { get; set; }
    public Guid AssignmentId { get; set; }
    public Assignment Assignment { get; set; } = null!;
    public Guid CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public CycleState State { get; set; }
    public DateTimeOffset SubmissionDueAt { get; set; }
    public DateTimeOffset ReviewDueAt { get; set; }
    public DateTimeOffset ReworkDueAt { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public int Version { get; set; } = 1;
    public List<ReviewCriterion> Criteria { get; } = [];
}

public class ReviewCriterion
{
    public Guid Id { get; set; }
    public Guid CycleId { get; set; }
    public int Position { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }
}
