using Models.Entities;

namespace Application.Interfaces.Repositories;

public interface IReviewCycleRepository : IRepository<ReviewCycle>
{
    Task LockAsync(Guid cycleId, CancellationToken ct);
    Task LockForRemarkAsync(Guid remarkId, CancellationToken ct);
    Task LockForEntryAsync(Guid entryId, CancellationToken ct);
    Task<AuditEntry[]> ListExtensionsAsync(Guid cycleId, CancellationToken ct);
    Task<string?> FindCancellationReasonAsync(Guid cycleId, CancellationToken ct);
    Task<ReviewCycle?> FindWithDetailsAsync(Guid cycleId, CancellationToken ct);
    Task<ReviewCycle?> FindWithDetailsForUpdateAsync(Guid cycleId, CancellationToken ct);
    Task<ReviewCycle?> FindByAssignmentAsync(Guid assignmentId, CancellationToken ct);
    Task<Guid?> FindIdByAssignmentAsync(Guid assignmentId, CancellationToken ct);
    Task<ReviewCycle[]> ListForCourseAsync(Guid courseId, bool includeDrafts, CancellationToken ct);
}
