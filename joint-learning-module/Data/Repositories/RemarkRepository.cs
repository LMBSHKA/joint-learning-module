using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;

namespace Data.Repositories;

internal sealed class RemarkRepository(ReviewDb db) : Repository<Remark>(db), IRemarkRepository
{
    public Task<Remark?> FindPublicationAsync(Guid authorId, Guid key, CancellationToken ct) =>
        ReadOnly.SingleOrDefaultAsync(r => r.AuthorId == authorId && r.IdempotencyKey == key, ct);

    public Task<AuditEntry[]> ListCardEventsAsync(Remark remark, CancellationToken ct) =>
        Db.AuditLog.AsNoTracking().Where(a => a.EntityType == "remark" && a.EntityId == remark.Id
            && ((a.ActorId == remark.AuthorId && a.Action == "clarifyRemark") ||
                a.Action == "disputeRemark" || a.Action == "resolveDispute" || a.Action == "reassignTask" ||
                a.Action == "withdrawRemark"))
            .ToArrayAsync(ct);
}
