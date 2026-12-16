using Application.DTO.Cycles;

namespace Application.Interfaces.Services;

public interface IDraftService
{
    Task<Settings> CreateAsync(Guid assignmentId, SettingsInput input, CancellationToken ct);
    Task<Settings> GetAsync(Guid cycleId, CancellationToken ct);
    Task<Settings> UpdateAsync(Guid cycleId, UpdateSettings input, CancellationToken ct);
}
