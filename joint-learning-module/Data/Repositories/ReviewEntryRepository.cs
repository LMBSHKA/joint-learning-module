using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;

namespace Data.Repositories;

internal sealed class ReviewEntryRepository(ReviewDb db) : Repository<ReviewEntry>(db), IReviewEntryRepository
{
    private IQueryable<ReviewEntry> WithReviewers =>
        ReadOnly.AsSingleQuery().Include(e => e.Versions).ThenInclude(v => v.Artifact)
            .Include(e => e.Exceptions)
            .Include(e => e.Remarks).ThenInclude(r => r.Task)
            .Include(e => e.Team).Include(e => e.Coordinator)
            .Include(e => e.Assignments.Where(a => a.EndedAt == null || a.Completion != null)).ThenInclude(a => a.Reviewer)
            .Include(e => e.Assignments.Where(a => a.EndedAt == null || a.Completion != null)).ThenInclude(a => a.Completion)
            .OrderBy(e => e.Team.Name).ThenBy(e => e.Id);

    private IQueryable<ReviewEntry> WithRemarkSummaries =>
        WithReviewers
            .Include(e => e.Remarks).ThenInclude(r => r.Criterion)
            .Include(e => e.Remarks).ThenInclude(r => r.Task).ThenInclude(t => t!.Assignee);

    private IQueryable<ReviewEntry> WithDetails =>
        WithRemarkSummaries
            .Include(e => e.Remarks).ThenInclude(r => r.Author)
            .Include(e => e.Cycle).ThenInclude(c => c.Course)
            .Include(e => e.Cycle).ThenInclude(c => c.Assignment)
            .Include(e => e.Versions).ThenInclude(v => v.Author);

    public Task<ReviewEntry?> FindWithDetailsAsync(Guid entryId, CancellationToken ct) =>
        WithDetails.SingleOrDefaultAsync(e => e.Id == entryId, ct);

    public Task<AuditEntry[]> ListReplacementsAsync(Guid entryId, CancellationToken ct) =>
        Db.AuditLog.AsNoTracking().Where(a => a.EntityType == "entry" && a.EntityId == entryId &&
            a.Action == "replaceAssignment").ToArrayAsync(ct);

    public Task<ReviewEntry?> FindForSubmissionAsync(Guid entryId, CancellationToken ct) =>
        Entities.Include(e => e.Cycle).Include(e => e.Versions).Include(e => e.Exceptions)
            .SingleOrDefaultAsync(e => e.Id == entryId, ct);

    public Task<ReviewEntry?> FindForReviewAsync(Guid entryId, bool forUpdate, CancellationToken ct)
    {
        var query = forUpdate ? WithDetails.AsTracking() : WithDetails;
        return query.Include(e => e.Cycle).ThenInclude(c => c.Criteria)
            .SingleOrDefaultAsync(e => e.Id == entryId, ct);
    }

    public Task<ReviewEntry?> FindForRemarkAsync(Guid remarkId, bool forUpdate, CancellationToken ct)
    {
        var query = forUpdate ? WithDetails.AsTracking() : WithDetails;
        return query.Include(e => e.Remarks).ThenInclude(r => r.Attempts).ThenInclude(a => a.Author)
            .Include(e => e.Remarks).ThenInclude(r => r.Attempts).ThenInclude(a => a.ReviewerAssignment)
                .ThenInclude(a => a!.Reviewer)
            .SingleOrDefaultAsync(e => e.Remarks.Any(r => r.Id == remarkId), ct);
    }

    public Task<ReviewEntry?> FindWithCycleAsync(Guid entryId, CancellationToken ct) =>
        ReadOnly.Include(e => e.Cycle).Include(e => e.Exceptions).SingleOrDefaultAsync(e => e.Id == entryId, ct);

    public Task<ReviewEntry[]> ListForCycleAsync(Guid cycleId, CancellationToken ct) =>
        WithReviewers.Where(e => e.CycleId == cycleId).ToArrayAsync(ct);

    public Task<ReviewEntry[]> ListForQueueAsync(Guid cycleId, CancellationToken ct) =>
        WithRemarkSummaries.Where(e => e.CycleId == cycleId).ToArrayAsync(ct);

    public Task<ReviewEntry[]> ListForUpdateAsync(Guid cycleId, CancellationToken ct) =>
        WithReviewers.AsTracking().Where(e => e.CycleId == cycleId).ToArrayAsync(ct);

    public Task<ReviewEntry[]> ListForCourseAsync(Guid courseId, CancellationToken ct) =>
        WithReviewers.Where(e => e.Cycle.CourseId == courseId).ToArrayAsync(ct);

    public Task<Dictionary<Guid, ReviewEntry>> GetByTeamForUpdateAsync(Guid cycleId, CancellationToken ct) =>
        Entities.Include(e => e.Assignments).Where(e => e.CycleId == cycleId)
            .ToDictionaryAsync(e => e.TeamId, ct);
}
