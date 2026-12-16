using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;

namespace Data.Repositories;

internal sealed class CourseMembershipRepository(ReviewDb db)
    : Repository<CourseMembership>(db), ICourseMembershipRepository
{
    private IQueryable<CourseMembership> Active => Db.ActiveCourseMembers().Include(m => m.Course);

    public Task<CourseMembership?> FindActiveAsync(Guid userId, Guid courseId, CancellationToken ct) =>
        Active.SingleOrDefaultAsync(m => m.UserId == userId && m.CourseId == courseId, ct);

    public Task<CourseMembership[]> ListActiveForUserAsync(Guid userId, CancellationToken ct) =>
        Active.Where(m => m.UserId == userId)
            .OrderBy(m => m.Course.Title).ThenBy(m => m.Id)
            .ToArrayAsync(ct);
}
