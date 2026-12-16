using Application.DTO.Courses;
using Application.DTO.Teams;
using Application.Records;
using Models.Exceptions;

namespace Application.Teams;

public sealed class TeamRoster(TeamInfo[] teams, TeamMember[] members)
{
    private readonly ILookup<Guid, TeamMember> byUser = members.ToLookup(m => m.User.Id);

    public bool ContainsTeam(Guid id) => teams.Any(t => t.Id == id);
    public bool IsAuthor(Guid teamId, Guid userId) => byUser[userId].Any(m => m.Team.Id == teamId);
    public bool CanReview(Guid teamId, Guid userId) => byUser.Contains(userId) && !IsAuthor(teamId, userId);
    public TeamInfo? TeamOf(Guid userId) => byUser[userId].FirstOrDefault()?.Team;
    public UserInfo[] Authors(Guid teamId) =>
        members.Where(m => m.Team.Id == teamId).Select(m => m.User).ToArray();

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
