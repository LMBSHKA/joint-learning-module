using Models.Entities;

namespace Application.Interfaces.Repositories;

public interface IRemarkRepository : IRepository<Remark>
{
    Task<Remark?> FindPublicationAsync(Guid authorId, Guid key, CancellationToken ct);
    Task<AuditEntry[]> ListCardEventsAsync(Remark remark, CancellationToken ct);
}
