using Application.DTO.Cycles;
using Application.Enums;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Mapping;
using Application.Rules;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Cycles;

public sealed class CycleQueries(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    ITeamDirectory directory,
    ICycleViews views,
    TimeProvider clock) : ICycleQueries
{
    public async Task<MyCycles> ListAsync(Guid courseId, CancellationToken ct)
    {
        var member = await access.RequireAsync(courseId, ct);
        var teacher = member.Role == CourseRole.Teacher;
        var cycles = await unitOfWork.ReviewCycles.ListForCourseAsync(courseId, includeDrafts: teacher, ct);
        var roster = await directory.LoadAsync(courseId, ct);
        var entries = await unitOfWork.ReviewEntries.ListForCourseAsync(courseId, ct);
        var byCycle = entries.ToLookup(e => e.CycleId);
        var items = new List<CycleListItem>();
        var now = clock.GetUtcNow();
        foreach (var cycle in cycles)
        {
            Role[] roles = teacher ? [Role.Teacher] : byCycle[cycle.Id]
                .SelectMany(e => CycleRules.Roles(cycle, e, member, roster)).Distinct().Order().ToArray();
            if (roles.Length > 0)
                items.Add(new CycleListItem(cycle.ToRef(), cycle.Assignment.ToRef(), roles,
                    CycleRules.NextDueAt(cycle),
                    [AllowedAction.OpenCycle, .. CycleRules.Actions(cycle, member.Course, member.Role, now)]));
        }

        var available = teacher && member.Course.ClosedAt == null
            ? await unitOfWork.Assignments.ListAvailableAsync(courseId, ct)
            : [];
        return new MyCycles(member.Course.ToInfo(), items.ToArray(), available);
    }

    public async Task<Cycle> GetAsync(Guid cycleId, CancellationToken ct)
    {
        var (cycle, member) = await RequireCycleAsync(cycleId, ct);
        var (overview, _) = await OverviewAsync(cycle, member, ct);
        return overview;
    }

    public async Task<CycleQueue> QueueAsync(Guid cycleId, RemarkState? state, ReviewState? reviewState, Guid? teamId,
        bool? overdue, CancellationToken ct)
    {
        var (cycle, member) = await RequireCycleAsync(cycleId, ct);
        var entries = await unitOfWork.ReviewEntries.ListForQueueAsync(cycleId, ct);
        var visible = await VisibleEntriesAsync(cycle, member, entries, ct);
        var now = clock.GetUtcNow();
        var queue = new List<QueueEntry>();
        foreach (var (entry, summary) in visible)
        {
            if (!summary.AllowedActions.Contains(AllowedAction.ViewEntry) ||
                teamId.HasValue && entry.TeamId != teamId ||
                reviewState.HasValue && summary.ReviewState != reviewState)
                continue;

            var remarks = entry.ToRemarks(now);
            if (state.HasValue || overdue.HasValue)
            {
                remarks = remarks.Where(r => (!state.HasValue || r.State == state) &&
                    (!overdue.HasValue || r.IsOverdue == overdue)).ToArray();
                if (remarks.Length == 0)
                    continue;
            }
            var completion = entry.CurrentCompletion();
            queue.Add(new QueueEntry(summary, completion?.CompletedAt, completion?.NoRemarks, remarks));
        }
        return new CycleQueue(cycle.ToRef(), cycle.ToDeadlines(), CycleRules.NextDueAt(cycle), queue.ToArray());
    }

    public async Task<CycleResult> ResultAsync(Guid cycleId, CancellationToken ct)
    {
        var (cycle, member) = await RequireCycleAsync(cycleId, ct);
        var (overview, entries) = await OverviewAsync(cycle, member, ct);
        if (!overview.AllowedActions.Contains(AllowedAction.ViewResult))
            throw DomainException.Blocked();

        var reason = cycle.State == CycleState.Cancelled
            ? await unitOfWork.ReviewCycles.FindCancellationReasonAsync(cycleId, ct) : null;
        return new CycleResult(cycle.ToRef(), overview.Assignment, overview.Counts, overview.Entries, entries.ToExceptions(),
            cycle.ClosedAt, reason, overview.AllowedActions.Where(a => a != AllowedAction.ViewResult).ToArray());
    }

    private async Task<(ReviewCycle Cycle, CourseMembership Member)> RequireCycleAsync(Guid cycleId, CancellationToken ct)
    {
        var cycle = await unitOfWork.ReviewCycles.FindWithDetailsAsync(cycleId, ct)
            ?? throw DomainException.NotFound();
        return (cycle, await access.RequireAsync(cycle.CourseId, ct));
    }

    private async Task<(Cycle Overview, ReviewEntry[] Entries)> OverviewAsync(ReviewCycle cycle,
        CourseMembership member, CancellationToken ct)
    {
        var entries = await unitOfWork.ReviewEntries.ListForCycleAsync(cycle.Id, ct);
        var visible = await VisibleEntriesAsync(cycle, member, entries, ct);
        var selected = visible.Select(item => item.Entry).ToArray();
        var summaries = visible.Select(item => item.Summary).ToArray();
        var overview = await views.OverviewAsync(cycle, summaries, member, selected.ToCounts(), ct);
        return (overview, selected);
    }

    private async Task<List<(ReviewEntry Entry, EntrySummary Summary)>> VisibleEntriesAsync(ReviewCycle cycle,
        CourseMembership member, ReviewEntry[] entries, CancellationToken ct)
    {
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var ready = cycle.State is CycleState.Submission or CycleState.Rework && member.Role == CourseRole.Student
            ? await unitOfWork.Artifacts.ReadyEntryIdsAsync(cycle.Id, member.UserId, ct)
            : [];
        var visible = new List<(ReviewEntry, EntrySummary)>();
        foreach (var entry in entries)
        {
            var roles = CycleRules.Roles(cycle, entry, member, roster);
            if (roles.Length == 0)
                continue;
            visible.Add((entry, views.Summary(entry, roster, roles, cycle, ready.Contains(entry.Id))));
        }
        if (visible.Count == 0 && member.Role != CourseRole.Teacher)
            throw DomainException.NotFound();
        return visible;
    }
}
