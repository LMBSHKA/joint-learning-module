using Application.DTO.Courses;
using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;

namespace Data.Repositories;

internal sealed class AssignmentRepository(ReviewDb db) : Repository<Assignment>(db), IAssignmentRepository
{
    public Task<AssignmentRef[]> ListAvailableAsync(Guid courseId, CancellationToken ct) =>
        ReadOnly.Where(a => a.CourseId == courseId && !Db.ReviewCycles.Any(c => c.AssignmentId == a.Id))
            .OrderBy(a => a.DisplayNumber)
            .Select(a => new AssignmentRef(a.Id, a.Title, a.DisplayNumber))
            .ToArrayAsync(ct);
}
