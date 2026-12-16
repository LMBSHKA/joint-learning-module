using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;
using Models.Enums;

namespace Data.Repositories;

internal sealed class ArtifactRepository(ReviewDb db) : Repository<Artifact>(db), IArtifactRepository
{
    public Task<HashSet<Guid>> ReadyEntryIdsAsync(Guid cycleId, Guid ownerId, CancellationToken ct) =>
        ReadOnly.Where(a => a.OwnerId == ownerId && a.DeletedAt == null && a.State == ArtifactState.Ready
                && !Db.WorkVersions.Any(v => v.ArtifactId == a.Id)
                && Db.ReviewEntries.Any(e => e.Id == a.ReviewEntryId && e.CycleId == cycleId && e.CoordinatorId == ownerId))
            .Select(a => a.ReviewEntryId).Distinct().ToHashSetAsync(ct);

    public async Task<bool> TrySaveInspectionAsync(Artifact artifact, ArtifactState result, CancellationToken ct) =>
        await Entities.Where(a => a.Id == artifact.Id && a.Version == artifact.Version && a.DeletedAt == null
                && Db.ReviewEntries.Any(e => e.Id == a.ReviewEntryId && e.Cycle.ClosedAt == null &&
                    e.CoordinatorId == a.OwnerId))
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.State, result)
                .SetProperty(a => a.Version, a => a.Version + 1), ct) == 1;
}
