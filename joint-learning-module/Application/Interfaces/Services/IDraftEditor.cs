using Models.Entities;

namespace Application.Interfaces.Services;

public interface IDraftEditor
{
    Task<ReviewCycle> EditAsync(Guid cycleId, int expectedVersion, CancellationToken ct);
}
