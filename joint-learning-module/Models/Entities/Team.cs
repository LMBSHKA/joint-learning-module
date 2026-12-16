using Models.Interfaces;

namespace Models.Entities;

public class Team : IEntity
{
    public Guid Id { get; set; }
    public Guid CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public required string Name { get; set; }
}
