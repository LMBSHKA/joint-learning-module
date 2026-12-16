using Application.DTO.Courses;
using Application.DTO.Teams;
using Application.Interfaces.Repositories;
using Application.Records;
using Microsoft.EntityFrameworkCore;
using Models.Entities;

namespace Data.Repositories;

internal sealed class TeamMembershipRepository(ReviewDb db)
    : Repository<TeamMembership>(db), ITeamMembershipRepository
{
    public Task<bool> IsActiveAsync(Guid userId, Guid teamId, Guid courseId, CancellationToken ct) =>
        Db.ActiveTeamMembers().AnyAsync(m => m.UserId == userId && m.TeamId == teamId
            && m.Team.CourseId == courseId, ct);

    public Task<UserTeam[]> ListActiveForUserAsync(Guid userId, CancellationToken ct) =>
        Db.ActiveTeamMembers().Where(m => m.UserId == userId)
            .OrderBy(m => m.Team.Name).ThenBy(m => m.TeamId)
            .Select(m => new UserTeam(m.Team.CourseId, new TeamInfo(m.TeamId, m.Team.Name)))
            .ToArrayAsync(ct);

    public Task<TeamMember[]> ListActiveForCourseAsync(Guid courseId, CancellationToken ct) =>
        Db.ActiveTeamMembers().Where(m => m.Team.CourseId == courseId)
            .OrderBy(m => m.User.DisplayName).ThenBy(m => m.UserId).ThenBy(m => m.TeamId)
            .Select(m => new TeamMember(
                new UserInfo(m.UserId, m.User.DisplayName), new TeamInfo(m.TeamId, m.Team.Name)))
            .ToArrayAsync(ct);
}
