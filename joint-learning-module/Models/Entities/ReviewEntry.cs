using Models.Interfaces;

namespace Models.Entities;

public class ReviewEntry : IVersioned
{
    // Id also participates in the composite foreign key for the pinned version.
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CycleId { get; set; }
    public ReviewCycle Cycle { get; set; } = null!;
    public Guid TeamId { get; set; }
    public Team Team { get; set; } = null!;
    public Guid CoordinatorId { get; set; }
    public User Coordinator { get; set; } = null!;
    public Guid? ReviewVersionId { get; set; }
    public List<WorkVersion> Versions { get; } = [];
    public List<Remark> Remarks { get; } = [];
    public List<ReviewException> Exceptions { get; } = [];
    public int Version { get; set; } = 1;
    public List<ReviewerAssignment> Assignments { get; } = [];
}
