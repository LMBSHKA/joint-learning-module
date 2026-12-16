using Application.DTO.Courses;

namespace Application.DTO.Teams;

public sealed record Candidate(UserInfo User, TeamInfo Team, bool Eligible, string? ReasonCode);
