using Application.DTO.Courses;

namespace Application.DTO.Remarks;

public sealed record AssigneeOptions(Guid RemarkId, int Version, UserInfo[] Assignees, DateTimeOffset ReworkDueAt);
