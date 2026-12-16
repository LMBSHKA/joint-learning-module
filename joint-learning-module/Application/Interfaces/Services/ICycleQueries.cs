using Application.DTO.Cycles;

namespace Application.Interfaces.Services;

public interface ICycleQueries
{
    Task<MyCycles> ListAsync(Guid courseId, CancellationToken ct);
    Task<Cycle> GetAsync(Guid cycleId, CancellationToken ct);
    Task<CycleResult> ResultAsync(Guid cycleId, CancellationToken ct);
}
