using Application.DTO.Cycles;
using Application.Enums;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Mapping;
using Application.Rules;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Cycles;

public sealed class CycleQueries(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    ITeamDirectory directory,
    ICycleViews views) : ICycleQueries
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
        foreach (var cycle in cycles)
        {
            Role[] roles = teacher ? [Role.Teacher] : byCycle[cycle.Id]
                .SelectMany(e => CycleRules.Roles(cycle, e, member, roster)).Distinct().Order().ToArray();
            if (roles.Length > 0)
                items.Add(new CycleListItem(cycle.ToRef(), cycle.Assignment.ToRef(), roles,
                    CycleRules.NextDueAt(cycle),
                    [AllowedAction.OpenCycle, .. CycleRules.Actions(cycle.State, member.Course, member.Role)]));
        }

        var available = teacher && member.Course.ClosedAt == null
            ? await unitOfWork.Assignments.ListAvailableAsync(courseId, ct)
            : [];
        return new MyCycles(member.Course.ToInfo(), items.ToArray(), available);
    }

    public async Task<Cycle> GetAsync(Guid cycleId, CancellationToken ct)
    {
        var cycle = await unitOfWork.ReviewCycles.FindWithDetailsAsync(cycleId, ct)
            ?? throw DomainException.NotFound();
        var member = await access.RequireAsync(cycle.CourseId, ct);
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var entries = await unitOfWork.ReviewEntries.ListForCycleAsync(cycleId, ct);
        var ready = cycle.State == CycleState.Submission && member.Role == CourseRole.Student
            ? await unitOfWork.Artifacts.ReadyEntryIdsAsync(cycle.Id, member.UserId, ct)
            : [];
        var visible = new List<EntrySummary>();
        foreach (var entry in entries)
        {
            var roles = CycleRules.Roles(cycle, entry, member, roster);
            if (roles.Length != 0)
                visible.Add(views.Summary(entry, roster, roles, cycle, ready.Contains(entry.Id)));
        }
        if (visible.Count == 0 && member.Role != CourseRole.Teacher)
            throw DomainException.NotFound();
        return cycle.ToOverview(visible.ToArray(), member);
    }
}
