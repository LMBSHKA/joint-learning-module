using Application.DTO.Teams;
using Models.Enums;

namespace Application.DTO.Cycles;

public sealed record CycleException(IssueTarget TargetType, Guid TargetId, TeamInfo Team, string Reason,
    DateTimeOffset CreatedAt, Guid EntryId, int? RemarkNumber);
