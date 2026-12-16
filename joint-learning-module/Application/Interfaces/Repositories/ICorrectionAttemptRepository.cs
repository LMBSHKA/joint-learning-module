using Models.Entities;

namespace Application.Interfaces.Repositories;

public interface ICorrectionAttemptRepository : IRepository<CorrectionAttempt>
{
    Task<CorrectionAttempt?> FindSubmissionAsync(Guid authorId, Guid key, CancellationToken ct);
}
