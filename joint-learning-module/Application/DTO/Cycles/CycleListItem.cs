using Application.DTO.Courses;
using Application.Enums;

namespace Application.DTO.Cycles;

public sealed record CycleListItem(CycleRef Cycle, AssignmentRef Assignment, Role[] Roles,
    DateTimeOffset? NextDueAt, AllowedAction[] AllowedActions);
