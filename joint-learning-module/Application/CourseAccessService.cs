using Data;
using Microsoft.EntityFrameworkCore;
using Models;

namespace Application;

public sealed class CourseAccessService(ReviewDb db)
{
    private User? current;
    internal User Current => current ?? throw DomainException.SessionExpired();

    public async Task<bool> AuthenticateAsync(string subject, CancellationToken ct)
    {
        current = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Subject == subject && u.Active, ct);
        return current != null;
    }

    internal IQueryable<CourseMembership> ActiveMembers => db.CourseMemberships.AsNoTracking()
        .Where(m => m.User.Active && m.Status == MembershipStatus.Active && m.RevokedAt == null);

    internal IQueryable<TeamMembership> ActiveTeams => db.TeamMemberships.AsNoTracking()
        .Where(m => m.LeftAt == null && ActiveMembers.Any(c => c.UserId == m.UserId
            && c.CourseId == m.Team.CourseId && c.Role == CourseRole.Student));

    internal async Task<CourseMembership> RequireAsync(Guid courseId, CancellationToken ct)
    {
        var user = Current;
        return await ActiveMembers.Include(m => m.Course)
            .SingleOrDefaultAsync(m => m.UserId == user.Id && m.CourseId == courseId, ct)
            ?? throw DomainException.NotFound();
    }

    internal async Task<CourseMembership> RequireTeacherAsync(Guid courseId, CancellationToken ct)
    {
        var member = await RequireAsync(courseId, ct);
        return member.Role == CourseRole.Teacher ? member : throw DomainException.Forbidden();
    }
}
