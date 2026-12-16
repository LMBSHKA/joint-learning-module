using Models.Interfaces;

namespace Models.Entities;

public class Assignment : IEntity
{
    public Guid Id { get; set; }
    public Guid CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public required string DisplayNumber { get; set; }
    public required string Title { get; set; }
    public required string Format { get; set; }
    public required string ExpectedResult { get; set; }
}
