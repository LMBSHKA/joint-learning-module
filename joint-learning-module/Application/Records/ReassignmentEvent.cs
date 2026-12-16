using Application.DTO.Courses;

namespace Application.Records;

public sealed record ReassignmentEvent(int Version, string AuthorName, UserInfo PreviousAssignee,
    UserInfo Assignee, DateTimeOffset PreviousDueAt, DateTimeOffset DueAt);
