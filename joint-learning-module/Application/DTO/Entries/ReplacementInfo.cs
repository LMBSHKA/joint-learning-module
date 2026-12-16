using Application.DTO.Courses;
using Application.Enums;

namespace Application.DTO.Entries;

public sealed record ReplacementInfo(int Version, AssignmentRole Role, UserInfo Previous, UserInfo Current,
    UserInfo Teacher, DateTimeOffset EndedAt, string Reason);
