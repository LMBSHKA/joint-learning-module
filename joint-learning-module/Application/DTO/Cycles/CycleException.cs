using Application.DTO.Teams;
using Application.Enums;

namespace Application.DTO.Cycles;

public sealed record CycleException(IssueTarget TargetType, Guid TargetId, TeamInfo Team, string Reason,
    DateTimeOffset CreatedAt);
