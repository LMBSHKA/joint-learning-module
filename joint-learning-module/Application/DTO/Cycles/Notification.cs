using Application.DTO.Courses;
using Application.DTO.Teams;
using Application.Enums;

namespace Application.DTO.Cycles;

public sealed record Notification(Guid Id, DateTimeOffset CreatedAt, UserInfo? Actor, string Action, string Message,
    NotificationTarget Target, Guid? EntryId, TeamInfo? Team, Guid? RemarkId, int? RemarkNumber,
    Guid? WorkVersionId, Guid? AttemptId, DateTimeOffset? DueAt);
