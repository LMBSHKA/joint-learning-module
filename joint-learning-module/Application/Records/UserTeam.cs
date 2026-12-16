using Application.DTO.Teams;

namespace Application.Records;

public sealed record UserTeam(Guid CourseId, TeamInfo Team);
