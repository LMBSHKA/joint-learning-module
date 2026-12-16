using Application.DTO.Cycles;
using Application.DTO.Entries;

namespace Application.Interfaces.Services;

public interface IAssignmentService
{
    Task<Settings> ReplaceAsync(Guid cycleId, UpdateEntries input, CancellationToken ct);
    Task<Entry> ReplaceAssignmentAsync(Guid entryId, ReplacementInput input, CancellationToken ct);
}
