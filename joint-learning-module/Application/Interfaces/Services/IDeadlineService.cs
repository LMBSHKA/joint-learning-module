using Application.DTO.Cycles;

namespace Application.Interfaces.Services;

public interface IDeadlineService
{
    Task<Cycle> ExtendAsync(Guid cycleId, ExtendDeadlineInput input, CancellationToken ct);
}
