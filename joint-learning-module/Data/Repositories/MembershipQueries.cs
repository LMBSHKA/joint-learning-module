using Microsoft.EntityFrameworkCore;
using Models.Entities;
using Models.Enums;

namespace Data.Repositories;

internal static class MembershipQueries
{
    internal static IQueryable<CourseMembership> ActiveCourseMembers(this ReviewDb db) =>
        db.CourseMemberships.AsNoTracking()
            .Where(m => m.User.Active && m.Status == MembershipStatus.Active && m.RevokedAt == null);

    internal static IQueryable<TeamMembership> ActiveTeamMembers(this ReviewDb db)
    {
        var students = db.ActiveCourseMembers().Where(m => m.Role == CourseRole.Student);
        return db.TeamMemberships.AsNoTracking()
            .Where(m => m.LeftAt == null && students.Any(s => s.UserId == m.UserId && s.CourseId == m.Team.CourseId));
    }
}
