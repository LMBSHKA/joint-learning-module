using Application.DTO.Courses;

namespace Application.DTO.Remarks;

public sealed record RemarkTaskInfo(Guid Id, UserInfo Assignee, DateTimeOffset DueAt, DateTimeOffset CreatedAt,
    bool IsOverdue, Guid CreatedBy, UserInfo OriginalAssignee, DateTimeOffset OriginalDueAt, bool IsActive);
