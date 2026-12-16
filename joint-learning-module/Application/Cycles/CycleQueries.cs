using Data;
using Microsoft.EntityFrameworkCore;
using Models;

namespace Application.Cycles;

public sealed record CycleListItem(CycleRef Cycle, AssignmentRef Assignment, Role[] Roles,
    DateTimeOffset? NextDueAt, AllowedAction[] AllowedActions);

public sealed record MyCycles(CourseInfo Course, CycleListItem[] Items, AssignmentRef[] AvailableAssignments);

public interface ICycleQueries
{
    Task<MyCycles> ListAsync(Guid courseId, CancellationToken ct);
    Task<Cycle> GetAsync(Guid cycleId, CancellationToken ct);
}

public sealed class CycleQueries(ReviewDb db, CourseAccessService access, TeamDirectory directory, CycleViews views) : ICycleQueries
{
    public async Task<MyCycles> ListAsync(Guid courseId, CancellationToken ct)
    {
        var member = await access.RequireAsync(courseId, ct);
        var teacher = member.Role == CourseRole.Teacher;
        var cycles = await db.ReviewCycles.AsNoTracking().Include(c => c.Assignment)
            .Where(c => c.CourseId == courseId && (teacher || c.State != CycleState.Draft))
            .OrderBy(c => c.Assignment.DisplayNumber).ThenBy(c => c.Id).ToArrayAsync(ct);
        var roster = await directory.LoadAsync(courseId, ct);
        var byCycle = await views.LoadByCycleAsync(courseId, ct);
        var items = new List<CycleListItem>();
        foreach (var cycle in cycles)
        {
            Role[] roles = teacher ? [Role.Teacher] : byCycle[cycle.Id]
                .SelectMany(e => CycleViews.Roles(cycle, e, member, roster)).Distinct().Order().ToArray();
            if (roles.Length > 0)
                items.Add(new CycleListItem(cycle.ToRef(), cycle.Assignment.ToRef(), roles,
                    CycleViews.NextDueAt(cycle), [AllowedAction.OpenCycle, .. CycleViews.Actions(cycle, member)]));
        }

        AssignmentRef[] available = [];
        if (teacher && member.Course.ClosedAt == null)
        {
            available = await db.Assignments.Where(a => a.CourseId == courseId
                    && !db.ReviewCycles.Any(c => c.AssignmentId == a.Id))
                .OrderBy(a => a.DisplayNumber).Select(a => a.ToRef()).ToArrayAsync(ct);
        }
        return new MyCycles(member.Course.ToInfo(), items.ToArray(), available);
    }

    public async Task<Cycle> GetAsync(Guid cycleId, CancellationToken ct)
    {
        var cycle = await db.ReviewCycles.AsNoTracking().Include(c => c.Course).Include(c => c.Assignment)
            .Include(c => c.Criteria).SingleOrDefaultAsync(c => c.Id == cycleId, ct)
            ?? throw DomainException.NotFound();
        var member = await access.RequireAsync(cycle.CourseId, ct);
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var entries = await views.LoadEntriesAsync(cycleId, ct);
        var visible = new List<EntrySummary>();
        foreach (var entry in entries)
        {
            var roles = CycleViews.Roles(cycle, entry, member, roster);
            if (roles.Length != 0)
                visible.Add(views.Summary(entry, roster, roles, cycle));
        }
        if (visible.Count == 0 && member.Role != CourseRole.Teacher)
            throw DomainException.NotFound();
        return CycleViews.Overview(cycle, visible.ToArray(), member);
    }

    internal async Task<CycleRef?> FindForAssignmentAsync(Guid id, CourseMembership member, CancellationToken ct)
    {
        var cycle = await db.ReviewCycles.AsNoTracking().SingleOrDefaultAsync(c => c.AssignmentId == id, ct);
        if (cycle == null || member.Role == CourseRole.Teacher)
            return cycle?.ToRef();

        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var entries = await views.LoadEntriesAsync(cycle.Id, ct);
        return entries.Any(e => CycleViews.Roles(cycle, e, member, roster).Length > 0) ? cycle.ToRef() : null;
    }
}
