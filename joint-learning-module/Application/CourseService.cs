using Application.Cycles;
using Data;
using Microsoft.EntityFrameworkCore;
using Models;

namespace Application;

public sealed class CourseService(ReviewDb db, CourseAccessService access)
{
    public async Task<Me> GetMeAsync(CancellationToken ct)
    {
        var user = await access.CurrentAsync(ct);
        var memberships = await access.ActiveMembers.Include(m => m.Course)
            .Where(m => m.UserId == user.Id).OrderBy(m => m.Course.Title).ThenBy(m => m.Id).ToArrayAsync(ct);
        var teams = await access.ActiveTeams.Where(m => m.UserId == user.Id)
            .OrderBy(m => m.Team.Name).ThenBy(m => m.TeamId)
            .Select(m => new { m.Team.CourseId, Team = new TeamInfo(m.TeamId, m.Team.Name) }).ToArrayAsync(ct);

        var byCourse = teams.ToLookup(t => t.CourseId, t => t.Team);
        return new Me(new UserInfo(user.Id, user.DisplayName), memberships.Select(m =>
            new CourseAccess(m.Course.ToInfo(), m.Role, byCourse[m.CourseId].ToArray())).ToArray());
    }

    public async Task<AssignmentCard> GetAssignmentAsync(Guid assignmentId, CancellationToken ct)
    {
        var user = await access.CurrentAsync(ct);
        var assignment = await db.Assignments.AsNoTracking().SingleOrDefaultAsync(a => a.Id == assignmentId, ct)
            ?? throw DomainException.NotFound();
        var member = await access.RequireAsync(assignment.CourseId, ct);
        var teacher = member.Role == CourseRole.Teacher;
        var teams = db.Teams.Where(t => t.CourseId == assignment.CourseId);
        if (!teacher)
            teams = teams.Where(t => access.ActiveTeams.Any(m => m.UserId == user.Id && m.TeamId == t.Id));

        var visible = await teams.OrderBy(t => t.Name).ThenBy(t => t.Id)
            .Select(t => new TeamInfo(t.Id, t.Name)).ToArrayAsync(ct);
        var cycle = await db.ReviewCycles.AsNoTracking().SingleOrDefaultAsync(
            c => c.AssignmentId == assignmentId && teacher, ct);
        AllowedAction[] actions = cycle != null ? [AllowedAction.OpenCycle] :
            teacher && member.Course.ClosedAt == null ? [AllowedAction.CreateCycle] : [];
        return new AssignmentCard(assignment.ToRef(), member.Course.ToInfo(), assignment.Format,
            assignment.ExpectedResult, visible, cycle?.ToRef(), actions);
    }
}
