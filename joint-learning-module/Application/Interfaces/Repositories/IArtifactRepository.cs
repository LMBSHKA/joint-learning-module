using Models.Entities;
using Models.Enums;

namespace Application.Interfaces.Repositories;

public interface IArtifactRepository : IRepository<Artifact>
{
    Task<HashSet<Guid>> ReadyEntryIdsAsync(Guid cycleId, Guid ownerId, CancellationToken ct);
    Task<bool> TrySaveInspectionAsync(Artifact artifact, ArtifactState result, CancellationToken ct);
}
