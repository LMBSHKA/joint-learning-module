using Application.DTO.Courses;
using Application.Enums;
using Models.Enums;

namespace Application.DTO.Cycles;

public sealed record Cycle(Guid Id, CycleState State, int Version, CourseInfo Course, AssignmentRef Assignment,
    Deadlines Deadlines, Criterion[] Criteria, EntrySummary[] Entries, Counts Counts, DateTimeOffset? NextDueAt,
    DeadlineExtension[] Extensions, AllowedAction[] AllowedActions);
