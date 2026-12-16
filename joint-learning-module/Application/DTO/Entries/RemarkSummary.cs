using Application.DTO.Courses;
using Application.DTO.Cycles;
using Models.Enums;

namespace Application.DTO.Entries;

public sealed record RemarkSummary(Guid Id, int Number, RemarkState State, Criterion Criterion,
    string Problem, UserInfo? Assignee, DateTimeOffset? DueAt, bool IsOverdue, bool TaskActive);
