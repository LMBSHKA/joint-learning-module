using Models.Interfaces;

namespace Models.Entities;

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
