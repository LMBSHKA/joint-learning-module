using Application.DTO.Courses;
using Application.Enums;

namespace Application.DTO.Remarks;

public sealed record ResolutionInfo(DisputeDecision Decision, UserInfo Teacher, string Reason,
    DateTimeOffset CreatedAt, Guid? AssigneeId, DateTimeOffset? DueAt);
