using Models.Entities;

namespace Application.Interfaces.Repositories;

public interface IReviewEntryRepository : IRepository<ReviewEntry>
{
    Task<ReviewEntry?> FindWithDetailsAsync(Guid entryId, CancellationToken ct);
    Task<AuditEntry[]> ListReplacementsAsync(Guid entryId, CancellationToken ct);
    Task<ReviewEntry?> FindForSubmissionAsync(Guid entryId, CancellationToken ct);
    Task<ReviewEntry?> FindForReviewAsync(Guid entryId, bool forUpdate, CancellationToken ct);
    Task<ReviewEntry?> FindForRemarkAsync(Guid remarkId, bool forUpdate, CancellationToken ct);
    Task<ReviewEntry?> FindWithCycleAsync(Guid entryId, CancellationToken ct);
    Task<ReviewEntry[]> ListForCycleAsync(Guid cycleId, CancellationToken ct);
    Task<ReviewEntry[]> ListForQueueAsync(Guid cycleId, CancellationToken ct);
    Task<ReviewEntry[]> ListForUpdateAsync(Guid cycleId, CancellationToken ct);
    Task<ReviewEntry[]> ListForCourseAsync(Guid courseId, CancellationToken ct);
    Task<Dictionary<Guid, ReviewEntry>> GetByTeamForUpdateAsync(Guid cycleId, CancellationToken ct);
}
