using Application.DTO.Cycles;
using Application.DTO.Teams;
using Application.Enums;

namespace Application.DTO.Courses;

public sealed record AssignmentCard(AssignmentRef Assignment, CourseInfo Course, string Format,
    string ExpectedResult, TeamInfo[] Teams, CycleRef? Cycle, AllowedAction[] AllowedActions);
