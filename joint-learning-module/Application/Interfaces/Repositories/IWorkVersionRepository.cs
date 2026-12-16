using Models.Entities;

namespace Application.Interfaces.Repositories;

public interface IWorkVersionRepository : IRepository<WorkVersion>
{
    Task<WorkVersion?> FindSubmissionAsync(Guid authorId, Guid key, CancellationToken ct);

    Task<bool> AnyForEntryAsync(Guid entryId, CancellationToken ct);
}
