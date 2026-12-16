using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;

namespace Data.Repositories;

internal sealed class RemarkRepository(ReviewDb db) : Repository<Remark>(db), IRemarkRepository
{
    public Task<Remark?> FindPublicationAsync(Guid authorId, Guid key, CancellationToken ct) =>
        ReadOnly.SingleOrDefaultAsync(r => r.AuthorId == authorId && r.IdempotencyKey == key, ct);
}
