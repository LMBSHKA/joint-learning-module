using Data;
using Microsoft.EntityFrameworkCore;
using Models;

namespace Application.Cycles;

public sealed class CycleViews(ReviewDb db, TeamDirectory directory)
{
    internal async Task<Settings> SettingsAsync(ReviewCycle cycle, CancellationToken ct)
    {
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var entries = await LoadEntriesAsync(cycle.Id, ct);
        return cycle.ToSettings(entries.Select(e => Summary(e, roster)).ToArray());
    }

    internal Task<ReviewEntry[]> LoadEntriesAsync(Guid cycleId, CancellationToken ct) =>
        db.ReviewEntries.AsNoTracking().Where(e => e.CycleId == cycleId)
            .Include(e => e.Team).Include(e => e.Coordinator)
            .Include(e => e.Assignments.Where(a => a.EndedAt == null)).ThenInclude(a => a.Reviewer)
            .OrderBy(e => e.Team.Name).ThenBy(e => e.Id).ToArrayAsync(ct);

    internal static Cycle Overview(ReviewCycle cycle, EntrySummary[] entries) =>
        new(cycle.Id, cycle.State, cycle.Version, cycle.Course.ToInfo(), cycle.Assignment.ToRef(),
            cycle.ToDeadlines(), cycle.ToCriteria(), entries, new Counts(entries.Length),
            cycle.State == CycleState.Submission ? cycle.SubmissionDueAt : null, []);

    internal static EntrySummary Summary(ReviewEntry entry, TeamDirectory.Roster roster)
    {
        var assignment = entry.Assignments.SingleOrDefault(a => a.EndedAt == null);
        var reviewer = assignment?.Reviewer;
        return new EntrySummary(entry.Id, entry.Version, new TeamInfo(entry.TeamId, entry.Team.Name),
            new UserInfo(entry.CoordinatorId, entry.Coordinator.DisplayName),
            reviewer == null ? null : new UserInfo(reviewer.Id, reviewer.DisplayName),
            reviewer == null ? null : roster.TeamOf(reviewer.Id), assignment?.Reason, [Role.Teacher],
            null, null, ReviewState.NotStarted, 0, []);
    }
}
