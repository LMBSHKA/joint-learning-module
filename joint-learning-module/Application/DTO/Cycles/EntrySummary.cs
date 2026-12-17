using Application.DTO.Courses;
using Application.DTO.Teams;
using Application.Enums;

namespace Application.DTO.Cycles;

public sealed record EntrySummary(Guid Id, int Version, TeamInfo Team, UserInfo Coordinator,
    UserInfo? Reviewer, TeamInfo? ReviewerTeam, string? AssignmentReason, Role[] Roles,
    Guid? ReviewVersionId, int? LatestVersionNumber, ReviewState ReviewState, int RemarkCount,
    bool WorkExcluded, UserInfo? ReviewCompletedBy, AllowedAction[] AllowedActions);
