namespace Models;

public class Course : IVersioned
{
    public Guid Id { get; set; }
    public required string Title { get; set; }
    public required string Term { get; set; }
    public required string Timezone { get; set; }
    public string WorkingDays { get; set; } = "[1,2,3,4,5]";
    public string Holidays { get; set; } = "[]";
    public DateTimeOffset? ClosedAt { get; set; }
    public int Version { get; set; } = 1;
}

public class Assignment
{
    public Guid Id { get; set; }
    public Guid CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public required string DisplayNumber { get; set; }
    public required string Title { get; set; }
    public required string Format { get; set; }
    public required string ExpectedResult { get; set; }
}
