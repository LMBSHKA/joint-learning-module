using Application.DTO.Cycles;
using Application.Enums;
using Models.Enums;

namespace Application.Interfaces.Services;

public interface ICycleQueries
{
    Task<MyCycles> ListAsync(Guid courseId, CancellationToken ct);
    Task<Cycle> GetAsync(Guid cycleId, CancellationToken ct);
    Task<CycleQueue> QueueAsync(Guid cycleId, RemarkState? state, ReviewState? reviewState, Guid? teamId,
        bool? overdue, CancellationToken ct);
    Task<CycleResult> ResultAsync(Guid cycleId, CancellationToken ct);
}
