using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;

namespace Data.Repositories;

internal sealed class WorkVersionRepository(ReviewDb db) : Repository<WorkVersion>(db), IWorkVersionRepository
{
    public Task<WorkVersion?> FindSubmissionAsync(Guid authorId, Guid key, CancellationToken ct) =>
        ReadOnly.SingleOrDefaultAsync(v => v.AuthorId == authorId && v.IdempotencyKey == key, ct);

    public Task<bool> AnyForEntryAsync(Guid entryId, CancellationToken ct) =>
        ReadOnly.AnyAsync(v => v.ReviewEntryId == entryId, ct);
}
