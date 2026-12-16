using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;

namespace Data.Repositories;

internal sealed class CorrectionAttemptRepository(ReviewDb db)
    : Repository<CorrectionAttempt>(db), ICorrectionAttemptRepository
{
    public Task<CorrectionAttempt?> FindSubmissionAsync(Guid authorId, Guid key, CancellationToken ct) =>
        ReadOnly.SingleOrDefaultAsync(a => a.AuthorId == authorId && a.IdempotencyKey == key, ct);
}
