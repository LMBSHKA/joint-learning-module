using Application.DTO.Courses;

namespace Application.DTO.Remarks;

public sealed record TaskChange(int Version, UserInfo Author, string Reason, UserInfo PreviousAssignee,
    UserInfo Assignee, DateTimeOffset PreviousDueAt, DateTimeOffset DueAt, DateTimeOffset CreatedAt);
