using Application.DTO.Cycles;

namespace Application.Interfaces.Services;

public interface ITransitionService
{
    Task<Readiness> CheckAsync(Guid cycleId, CancellationToken ct);
    Task<Cycle> StartAsync(Guid cycleId, StartInput input, CancellationToken ct);
}
