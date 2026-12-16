using Models.Interfaces;

namespace Models.Entities;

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
