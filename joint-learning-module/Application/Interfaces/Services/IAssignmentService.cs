using Application.DTO.Cycles;

namespace Application.Interfaces.Services;

public interface IAssignmentService
{
    Task<Settings> ReplaceAsync(Guid cycleId, UpdateEntries input, CancellationToken ct);
}
