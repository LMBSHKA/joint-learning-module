using Application.DTO.Courses;
using Application.DTO.Cycles;
using Application.Enums;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Mapping;
using Application.Rules;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Courses;

public sealed class CourseService(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    ITeamDirectory directory) : ICourseService
{
    public async Task<Me> GetMeAsync(CancellationToken ct)
    {
        var user = access.Current;
        var memberships = await unitOfWork.CourseMemberships.ListActiveForUserAsync(user.Id, ct);
        var teams = await unitOfWork.TeamMemberships.ListActiveForUserAsync(user.Id, ct);

        var byCourse = teams.ToLookup(t => t.CourseId, t => t.Team);
        return new Me(new UserInfo(user.Id, user.DisplayName), memberships.Select(m =>
            new CourseAccess(m.Course.ToInfo(), m.Role, byCourse[m.CourseId].ToArray())).ToArray());
    }

    public async Task<AssignmentCard> GetAssignmentAsync(Guid assignmentId, CancellationToken ct)
    {
        var user = access.Current;
        var assignment = await unitOfWork.Assignments.GetByIdAsync(assignmentId, ct)
            ?? throw DomainException.NotFound();
        var member = await access.RequireAsync(assignment.CourseId, ct);
        var teacher = member.Role == CourseRole.Teacher;
        var visible = await unitOfWork.Teams.ListForCourseAsync(assignment.CourseId, teacher ? null : user.Id, ct);
        var cycle = await FindVisibleCycleAsync(assignmentId, member, ct);
        AllowedAction[] actions = cycle != null ? [AllowedAction.OpenCycle] :
            teacher && member.Course.ClosedAt == null ? [AllowedAction.CreateCycle] : [];
        return new AssignmentCard(assignment.ToRef(), member.Course.ToInfo(), assignment.Format,
            assignment.ExpectedResult, visible, cycle, actions);
    }

    private async Task<CycleRef?> FindVisibleCycleAsync(Guid assignmentId, CourseMembership member, CancellationToken ct)
    {
        var cycle = await unitOfWork.ReviewCycles.FindByAssignmentAsync(assignmentId, ct);
        if (cycle == null || member.Role == CourseRole.Teacher)
            return cycle?.ToRef();

        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var entries = await unitOfWork.ReviewEntries.ListForCycleAsync(cycle.Id, ct);
        return entries.Any(e => CycleRules.Roles(cycle, e, member, roster).Length > 0) ? cycle.ToRef() : null;
    }
}
