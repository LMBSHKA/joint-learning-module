using Application.DTO.Teams;
using Models.Enums;

namespace Application.DTO.Courses;

public sealed record CourseAccess(CourseInfo Course, CourseRole CourseRole, TeamInfo[] Teams);
