using Models.Interfaces;

namespace Models.Entities;

public class ReviewCriterion : IEntity
{
    public Guid Id { get; set; }
    public Guid CycleId { get; set; }
    public int Position { get; set; }
    public required string Title { get; set; }
    public string? Description { get; set; }
}
