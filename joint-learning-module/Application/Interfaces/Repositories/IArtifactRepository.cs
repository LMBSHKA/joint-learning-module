using Models.Entities;

namespace Application.Interfaces.Repositories;

public interface IArtifactRepository : IRepository<Artifact>
{
    Task<HashSet<Guid>> ReadyEntryIdsAsync(Guid cycleId, Guid ownerId, CancellationToken ct);
}
