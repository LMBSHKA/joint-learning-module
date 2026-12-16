using Application.DTO.Courses;
using Application.Enums;

namespace Application.Records;

internal sealed record ReplacementEvent(int Version, AssignmentRole Role, UserInfo Previous, UserInfo Current,
    string TeacherName, DateTimeOffset EndedAt, Guid? PreviousAssignmentId, Guid? AssignmentId);
