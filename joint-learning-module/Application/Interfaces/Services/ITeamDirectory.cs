using Application.DTO.Teams;
using Application.Teams;

namespace Application.Interfaces.Services;

public interface ITeamDirectory
{
    Task<TeamOptions> OptionsAsync(Guid courseId, Guid? authorTeamId, CancellationToken ct);
    Task<TeamRoster> LoadAsync(Guid courseId, CancellationToken ct);
}
