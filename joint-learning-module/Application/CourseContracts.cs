using Models;

namespace Application;

public enum AllowedAction { CreateCycle, OpenCycle, EditSettings, EditEntries, CheckReadiness, Start, UploadFile }

public sealed record UserInfo(Guid Id, string DisplayName);
public sealed record TeamInfo(Guid Id, string Name);
public sealed record CourseInfo(Guid Id, string Title, string Timezone, string Term);
public sealed record CourseAccess(CourseInfo Course, CourseRole CourseRole, TeamInfo[] Teams);
public sealed record Me(UserInfo User, CourseAccess[] Courses);
public sealed record AssignmentRef(Guid Id, string Title, string Number);
public sealed record CycleRef(Guid Id, CycleState State, int Version);
public sealed record AssignmentCard(AssignmentRef Assignment, CourseInfo Course, string Format,
    string ExpectedResult, TeamInfo[] Teams, CycleRef? Cycle, AllowedAction[] AllowedActions);

internal static class CourseMapping
{
    internal static CourseInfo ToInfo(this Course course) =>
        new(course.Id, course.Title, course.Timezone, course.Term);

    internal static AssignmentRef ToRef(this Assignment assignment) =>
        new(assignment.Id, assignment.Title, assignment.DisplayNumber);
}
