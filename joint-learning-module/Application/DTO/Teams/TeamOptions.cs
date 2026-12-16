namespace Application.DTO.Teams;

public sealed record TeamOptions(TeamInfo[] Teams, Candidate[] Coordinators, Candidate[] Reviewers);
