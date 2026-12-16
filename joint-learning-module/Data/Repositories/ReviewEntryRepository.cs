using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;

namespace Data.Repositories;

internal sealed class ReviewEntryRepository(ReviewDb db) : Repository<ReviewEntry>(db), IReviewEntryRepository
{
    private IQueryable<ReviewEntry> WithActiveReviewer =>
        ReadOnly.AsSingleQuery().Include(e => e.Versions).ThenInclude(v => v.Artifact)
            .Include(e => e.Team).Include(e => e.Coordinator)
            .Include(e => e.Assignments.Where(a => a.EndedAt == null)).ThenInclude(a => a.Reviewer)
            .OrderBy(e => e.Team.Name).ThenBy(e => e.Id);

    public Task<ReviewEntry?> FindWithDetailsAsync(Guid entryId, CancellationToken ct) =>
        WithActiveReviewer
            .Include(e => e.Cycle).ThenInclude(c => c.Course)
            .Include(e => e.Cycle).ThenInclude(c => c.Assignment)
            .Include(e => e.Versions).ThenInclude(v => v.Author)
            .SingleOrDefaultAsync(e => e.Id == entryId, ct);

    public Task<ReviewEntry?> FindWithCycleAsync(Guid entryId, CancellationToken ct) =>
        ReadOnly.Include(e => e.Cycle).SingleOrDefaultAsync(e => e.Id == entryId, ct);

    public Task<ReviewEntry[]> ListForCycleAsync(Guid cycleId, CancellationToken ct) =>
        WithActiveReviewer.Where(e => e.CycleId == cycleId).ToArrayAsync(ct);

    public Task<ReviewEntry[]> ListForPinningAsync(Guid cycleId, CancellationToken ct) =>
        WithActiveReviewer.AsTracking().Where(e => e.CycleId == cycleId).ToArrayAsync(ct);

    public Task<ReviewEntry[]> ListForCourseAsync(Guid courseId, CancellationToken ct) =>
        WithActiveReviewer.Where(e => e.Cycle.CourseId == courseId).ToArrayAsync(ct);

    public Task<Dictionary<Guid, ReviewEntry>> GetByTeamForUpdateAsync(Guid cycleId, CancellationToken ct) =>
        Entities.Include(e => e.Assignments).Where(e => e.CycleId == cycleId)
            .ToDictionaryAsync(e => e.TeamId, ct);
}
