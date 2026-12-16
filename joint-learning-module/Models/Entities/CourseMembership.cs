using Models.Enums;
using Models.Interfaces;

namespace Models.Entities;

public class CourseMembership : IEntity
{
    public Guid Id { get; set; }
    public Guid CourseId { get; set; }
    public Course Course { get; set; } = null!;
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public required CourseRole Role { get; set; }
    public MembershipStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}
