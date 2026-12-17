using Application.DTO.Cycles;
using Application.Enums;

namespace Application.Interfaces.Services;

public interface ITransitionService
{
    Task<Readiness> CheckAsync(Guid cycleId, Transition action, CancellationToken ct);
    Task<Cycle> StartAsync(Guid cycleId, StartInput input, CancellationToken ct);
    Task<Cycle> OpenReviewAsync(Guid cycleId, OpenReviewInput input, CancellationToken ct);
    Task<Cycle> OpenReworkAsync(Guid cycleId, OpenReworkInput input, CancellationToken ct);
    Task<Cycle> CloseAsync(Guid cycleId, CloseInput input, CancellationToken ct);
    Task<Cycle> CloseWithExceptionsAsync(Guid cycleId, CloseWithExceptionsInput input, CancellationToken ct);
    Task<Cycle> CancelAsync(Guid cycleId, CancelInput input, CancellationToken ct);
}
