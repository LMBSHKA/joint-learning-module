using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;
using Models.Enums;

namespace Data.Repositories;

internal sealed class ArtifactRepository(ReviewDb db) : Repository<Artifact>(db), IArtifactRepository
{
    public Task<HashSet<Guid>> ReadyEntryIdsAsync(Guid cycleId, Guid ownerId, CancellationToken ct) =>
        ReadOnly.Where(a => a.OwnerId == ownerId && a.DeletedAt == null && a.State == ArtifactState.Ready
                && Db.ReviewEntries.Any(e => e.Id == a.ReviewEntryId && e.CycleId == cycleId && e.CoordinatorId == ownerId))
            .Select(a => a.ReviewEntryId).Distinct().ToHashSetAsync(ct);
}
