using Models.Entities;

namespace Application.Interfaces.Repositories;

public interface IAuditRepository : IRepository<AuditEntry>
{
    Task<AuditEntry[]> ListForCycleAsync(Guid courseId, Guid cycleId, Guid[] entryIds, Guid[] remarkIds,
        CancellationToken ct);
}
