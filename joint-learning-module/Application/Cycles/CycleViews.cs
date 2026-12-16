using Data;
using Microsoft.EntityFrameworkCore;
using Models;

namespace Application.Cycles;

public sealed class CycleViews(ReviewDb db, TeamDirectory directory, TimeProvider clock)
{
    internal async Task<Settings> SettingsAsync(ReviewCycle cycle, CancellationToken ct)
    {
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var entries = await LoadEntriesAsync(cycle.Id, ct);
        return cycle.ToSettings(entries.Select(e => Summary(e, roster, [Role.Teacher], cycle)).ToArray());
    }

    private IQueryable<ReviewEntry> Entries =>
        db.ReviewEntries.AsNoTracking().Include(e => e.Team).Include(e => e.Coordinator)
            .Include(e => e.Assignments.Where(a => a.EndedAt == null)).ThenInclude(a => a.Reviewer)
            .OrderBy(e => e.Team.Name).ThenBy(e => e.Id);

    internal Task<ReviewEntry[]> LoadEntriesAsync(Guid cycleId, CancellationToken ct) =>
        Entries.Where(e => e.CycleId == cycleId).ToArrayAsync(ct);

    internal async Task<ILookup<Guid, ReviewEntry>> LoadByCycleAsync(Guid courseId, CancellationToken ct)
    {
        var entries = await Entries.Where(e => e.Cycle.CourseId == courseId).ToArrayAsync(ct);
        return entries.ToLookup(e => e.CycleId);
    }

    internal static DateTimeOffset? NextDueAt(ReviewCycle cycle) =>
        cycle.State == CycleState.Submission ? cycle.SubmissionDueAt : null;

    internal static AllowedAction[] Actions(ReviewCycle cycle, CourseMembership member) =>
        member.Role == CourseRole.Teacher && member.Course.ClosedAt == null && cycle.State == CycleState.Draft
            ? [AllowedAction.EditSettings, AllowedAction.EditEntries, AllowedAction.CheckReadiness] : [];

    internal static Cycle Overview(ReviewCycle cycle, EntrySummary[] entries, CourseMembership member) =>
        new(cycle.Id, cycle.State, cycle.Version, cycle.Course.ToInfo(), cycle.Assignment.ToRef(),
            cycle.ToDeadlines(), cycle.ToCriteria(), entries, new Counts(entries.Length),
            NextDueAt(cycle), Actions(cycle, member));

    internal static Role[] Roles(ReviewCycle cycle, ReviewEntry entry, CourseMembership member,
        TeamDirectory.Roster roster)
    {
        if (member.Role == CourseRole.Teacher)
            return [Role.Teacher];
        if (cycle.State == CycleState.Draft)
            return [];
        if (roster.IsAuthor(entry.TeamId, member.UserId))
            return entry.CoordinatorId == member.UserId ? [Role.Member, Role.Coordinator] : [Role.Member];
        if (roster.CanReview(entry.TeamId, member.UserId)
            && entry.Assignments.Any(a => a.EndedAt == null && a.ReviewerId == member.UserId))
            return [Role.Reviewer];
        return [];
    }

    internal EntrySummary Summary(ReviewEntry entry, TeamDirectory.Roster roster, Role[] roles, ReviewCycle cycle)
    {
        var upload = roles.Contains(Role.Coordinator) && cycle.State == CycleState.Submission
            && cycle.Course.ClosedAt == null && clock.GetUtcNow() < cycle.SubmissionDueAt;
        var assignment = entry.Assignments.SingleOrDefault(a => a.EndedAt == null);
        var reviewer = assignment?.Reviewer;
        return new EntrySummary(entry.Id, entry.Version, new TeamInfo(entry.TeamId, entry.Team.Name),
            new UserInfo(entry.CoordinatorId, entry.Coordinator.DisplayName),
            reviewer == null ? null : new UserInfo(reviewer.Id, reviewer.DisplayName),
            reviewer == null ? null : roster.TeamOf(reviewer.Id),
            roles.Contains(Role.Teacher) ? assignment?.Reason : null, roles, null, null, ReviewState.NotStarted, 0,
            upload ? [AllowedAction.UploadFile] : []);
    }
}
