using Application.DTO.Cycles;

namespace Application.Interfaces.Services;

public interface IReviewExceptionService
{
    Task<Readiness> AddAsync(Guid cycleId, AddExceptionInput input, CancellationToken ct);
}
