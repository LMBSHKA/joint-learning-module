using Application.DTO.Cycles;
using Application.Enums;

namespace Application.Interfaces.Services;

public interface ITransitionService
{
    Task<Readiness> CheckAsync(Guid cycleId, Transition action, CancellationToken ct);
    Task<Cycle> StartAsync(Guid cycleId, StartInput input, CancellationToken ct);
    Task<Cycle> OpenReviewAsync(Guid cycleId, OpenReviewInput input, CancellationToken ct);
}
