using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;

namespace Data.Repositories;

internal sealed class AuditRepository(ReviewDb db) : Repository<AuditEntry>(db), IAuditRepository
{
    public Task<AuditEntry[]> ListForCycleAsync(Guid courseId, Guid cycleId, Guid[] entryIds, Guid[] remarkIds,
        CancellationToken ct) =>
        ReadOnly.Where(a => a.CourseId == courseId &&
            (a.EntityType == "cycle" && a.EntityId == cycleId ||
             a.EntityType == "entry" && entryIds.Contains(a.EntityId) ||
             a.EntityType == "remark" && remarkIds.Contains(a.EntityId)))
            .ToArrayAsync(ct);
}
