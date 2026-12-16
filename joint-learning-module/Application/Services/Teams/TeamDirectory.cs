using Application.DTO.Teams;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Teams;

namespace Application.Services.Teams;

public sealed class TeamDirectory(IUnitOfWork unitOfWork, ICourseAccessService access) : ITeamDirectory
{
    public async Task<TeamOptions> OptionsAsync(Guid courseId, Guid? authorTeamId, CancellationToken ct)
    {
        await access.RequireTeacherAsync(courseId, ct);
        var roster = await LoadAsync(courseId, ct);
        return roster.Options(authorTeamId);
    }

    public async Task<TeamRoster> LoadAsync(Guid courseId, CancellationToken ct)
    {
        var teams = await unitOfWork.Teams.ListForCourseAsync(courseId, memberId: null, ct);
        var members = await unitOfWork.TeamMemberships.ListActiveForCourseAsync(courseId, ct);
        return new TeamRoster(teams, members);
    }
}
