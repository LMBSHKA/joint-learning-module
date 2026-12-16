using Application.DTO.Teams;
using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;

namespace Data.Repositories;

internal sealed class TeamRepository(ReviewDb db) : Repository<Team>(db), ITeamRepository
{
    public Task<TeamInfo[]> ListForCourseAsync(Guid courseId, Guid? memberId, CancellationToken ct)
    {
        var teams = ReadOnly.Where(t => t.CourseId == courseId);
        if (memberId.HasValue)
        {
            var memberships = Db.ActiveTeamMembers().Where(m => m.UserId == memberId.Value);
            teams = teams.Where(t => memberships.Any(m => m.TeamId == t.Id));
        }

        return teams.OrderBy(t => t.Name).ThenBy(t => t.Id)
            .Select(t => new TeamInfo(t.Id, t.Name))
            .ToArrayAsync(ct);
    }
}
