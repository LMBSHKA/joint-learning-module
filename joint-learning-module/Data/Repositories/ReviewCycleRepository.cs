using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;
using Models.Enums;

namespace Data.Repositories;

internal sealed class ReviewCycleRepository(ReviewDb db) : Repository<ReviewCycle>(db), IReviewCycleRepository
{
    // SQLite takes a write lock when the transaction starts. PostgreSQL needs a row lock.
    public Task LockAsync(Guid cycleId, CancellationToken ct) =>
        Db.Database.IsNpgsql()
            ? Db.Database.ExecuteSqlAsync($"SELECT id FROM review_cycles WHERE id = {cycleId} FOR UPDATE", ct)
            : Task.CompletedTask;

    // Keep the cycle and its assignments stable without serializing other remark commands.
    public Task LockForRemarkAsync(Guid remarkId, CancellationToken ct) =>
        Db.Database.IsNpgsql()
            ? Db.Database.ExecuteSqlAsync(
                $"SELECT id FROM review_cycles WHERE id = (SELECT cycle_id FROM remarks WHERE id = {remarkId}) FOR SHARE", ct)
            : Task.CompletedTask;

    // Keep the stage stable while saving an inspection, publishing or completing a review.
    public Task LockForEntryAsync(Guid entryId, CancellationToken ct) =>
        Db.Database.IsNpgsql()
            ? Db.Database.ExecuteSqlAsync(
                $"SELECT id FROM review_cycles WHERE id = (SELECT cycle_id FROM review_entries WHERE id = {entryId}) FOR SHARE", ct)
            : Task.CompletedTask;

    public Task<AuditEntry[]> ListExtensionsAsync(Guid cycleId, CancellationToken ct) =>
        Db.AuditLog.AsNoTracking().Where(a => a.EntityType == "cycle" && a.EntityId == cycleId &&
            a.Action == "extendDeadline").ToArrayAsync(ct);

    public Task<string?> FindCancellationReasonAsync(Guid cycleId, CancellationToken ct) =>
        Db.AuditLog.Where(a => a.EntityType == "cycle" && a.EntityId == cycleId && a.Action == "cancel")
            .Select(a => a.Reason).SingleOrDefaultAsync(ct);

    private IQueryable<ReviewCycle> WithDetails =>
        Entities.Include(c => c.Course).Include(c => c.Assignment).Include(c => c.Criteria);

    public Task<ReviewCycle?> FindWithDetailsAsync(Guid cycleId, CancellationToken ct) =>
        WithDetails.AsNoTracking().SingleOrDefaultAsync(c => c.Id == cycleId, ct);

    public Task<ReviewCycle?> FindWithDetailsForUpdateAsync(Guid cycleId, CancellationToken ct) =>
        WithDetails.SingleOrDefaultAsync(c => c.Id == cycleId, ct);

    public Task<ReviewCycle?> FindByAssignmentAsync(Guid assignmentId, CancellationToken ct) =>
        ReadOnly.SingleOrDefaultAsync(c => c.AssignmentId == assignmentId, ct);

    public Task<Guid?> FindIdByAssignmentAsync(Guid assignmentId, CancellationToken ct) =>
        ReadOnly.Where(c => c.AssignmentId == assignmentId).Select(c => (Guid?)c.Id).SingleOrDefaultAsync(ct);

    public Task<ReviewCycle[]> ListForCourseAsync(Guid courseId, bool includeDrafts, CancellationToken ct) =>
        ReadOnly.Include(c => c.Assignment)
            .Where(c => c.CourseId == courseId && (includeDrafts || c.State != CycleState.Draft))
            .OrderBy(c => c.Assignment.DisplayNumber).ThenBy(c => c.Id)
            .ToArrayAsync(ct);
}
