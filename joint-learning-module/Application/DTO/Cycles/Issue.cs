using Application.DTO.Teams;
using Application.Enums;

namespace Application.DTO.Cycles;

public sealed record Issue(string Code, string Message, string? Field, IssueTarget? TargetType = null,
    Guid? TargetId = null, TeamInfo? Team = null);
