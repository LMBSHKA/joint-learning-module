using Data;
using Microsoft.EntityFrameworkCore;
using Models;

namespace Application.Cycles;

public sealed record Candidate(UserInfo User, TeamInfo Team, bool Eligible, string? ReasonCode);
public sealed record TeamOptions(TeamInfo[] Teams, Candidate[] Coordinators, Candidate[] Reviewers);
public sealed record EntryInput(Guid TeamId, Guid CoordinatorId, Guid ReviewerId, string Reason);
public sealed record UpdateEntries(int ExpectedVersion, EntryInput[] Entries);

public interface ITeamDirectory
{
    Task<TeamOptions> OptionsAsync(Guid courseId, Guid? authorTeamId, CancellationToken ct);
}

public sealed class TeamDirectory(ReviewDb db, CourseAccessService access) : ITeamDirectory
{
    internal sealed record Member(UserInfo User, TeamInfo Team);

    internal sealed class Roster(TeamInfo[] teams, Member[] members)
    {
        private readonly ILookup<Guid, Member> byUser = members.ToLookup(m => m.User.Id);

        public bool ContainsTeam(Guid id) => teams.Any(t => t.Id == id);
        public bool IsAuthor(Guid teamId, Guid userId) => byUser[userId].Any(m => m.Team.Id == teamId);
        public bool CanReview(Guid teamId, Guid userId) => byUser.Contains(userId) && !IsAuthor(teamId, userId);
        public TeamInfo? TeamOf(Guid userId) => byUser[userId].FirstOrDefault()?.Team;

        public TeamOptions Options(Guid? teamId)
        {
            if (teamId == null)
                return new TeamOptions(teams, [], []);
            if (!ContainsTeam(teamId.Value))
                throw DomainException.NotFound();

            var authors = members.Where(m => m.Team.Id == teamId)
                .Select(m => new Candidate(m.User, m.Team, true, null));
            var reviewers = members.DistinctBy(m => m.User.Id).Select(m =>
            {
                var eligible = CanReview(teamId.Value, m.User.Id);
                return new Candidate(m.User, m.Team, eligible, eligible ? null : "AUTHOR_TEAM");
            });
            return new TeamOptions(teams, authors.ToArray(), reviewers.ToArray());
        }
    }

    public async Task<TeamOptions> OptionsAsync(Guid courseId, Guid? authorTeamId, CancellationToken ct)
    {
        await access.RequireTeacherAsync(courseId, ct);
        return (await LoadAsync(courseId, ct)).Options(authorTeamId);
    }

    internal async Task<Roster> LoadAsync(Guid courseId, CancellationToken ct)
    {
        var teams = await db.Teams.Where(t => t.CourseId == courseId)
            .OrderBy(t => t.Name).ThenBy(t => t.Id).Select(t => new TeamInfo(t.Id, t.Name)).ToArrayAsync(ct);
        var members = await access.ActiveTeams.Where(m => m.Team.CourseId == courseId)
            .OrderBy(m => m.User.DisplayName).ThenBy(m => m.UserId).ThenBy(m => m.TeamId)
            .Select(m => new Member(new UserInfo(m.UserId, m.User.DisplayName), new TeamInfo(m.TeamId, m.Team.Name)))
            .ToArrayAsync(ct);
        return new Roster(teams, members);
    }
}
