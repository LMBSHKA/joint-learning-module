using Application.DTO.Courses;

namespace Application.DTO.Cycles;

public sealed record MyCycles(CourseInfo Course, CycleListItem[] Items, AssignmentRef[] AvailableAssignments);
