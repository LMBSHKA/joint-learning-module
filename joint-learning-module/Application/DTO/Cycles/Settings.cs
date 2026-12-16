using Application.DTO.Courses;
using Application.Enums;

namespace Application.DTO.Cycles;

public sealed record Settings(CycleRef Cycle, CourseInfo Course, AssignmentRef Assignment,
    Deadlines Deadlines, Criterion[] Criteria, EntrySummary[] Entries, AllowedAction[] AllowedActions);
