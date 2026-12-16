using Data;
using Models;

namespace Application.Cycles;

public interface ITransitionService
{
    Task<Readiness> CheckAsync(Guid cycleId, CancellationToken ct);
    Task<Cycle> StartAsync(Guid cycleId, StartInput input, CancellationToken ct);
}

public sealed class TransitionService(ReviewDb db, DraftService drafts, CourseAccessService access,
    TeamDirectory directory, CycleViews views, AuditTrail audit, TimeProvider clock) : ITransitionService
{
    public async Task<Readiness> CheckAsync(Guid cycleId, CancellationToken ct)
    {
        var cycle = await drafts.LoadAsync(cycleId, ct);
        await access.RequireTeacherAsync(cycle.CourseId, ct);
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var entries = await views.LoadEntriesAsync(cycleId, ct);
        var issues = Inspect(cycle, entries, roster, clock.GetUtcNow()).ToArray();
        return new Readiness(cycle.ToRef(), Transition.Start, issues.Length == 0, issues,
            new Counts(entries.Length), [], issues.Length == 0 ? [AllowedAction.Start] : []);
    }

    public async Task<Cycle> StartAsync(Guid cycleId, StartInput input, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var cycle = await drafts.LoadAsync(cycleId, ct);
        var teacher = await access.RequireTeacherAsync(cycle.CourseId, ct);
        AuditTrail.Advance(cycle, input.ExpectedVersion);

        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var entries = await views.LoadEntriesAsync(cycleId, ct);
        var blockers = Inspect(cycle, entries, roster, clock.GetUtcNow()).ToArray();
        if (blockers.Length != 0)
            throw new TransitionBlockedException(blockers);

        cycle.State = CycleState.Submission;
        audit.Record(cycle.CourseId, teacher.UserId, "cycle", cycle.Id, "start",
            new { cycle.Version, teams = entries.Length }, fromState: "draft", toState: "submission");
        await audit.SaveAsync(ct);
        await transaction.CommitAsync(ct);
        var summaries = entries.Select(e => views.Summary(e, roster, [Role.Teacher], cycle)).ToArray();
        return CycleViews.Overview(cycle, summaries, teacher);
    }

    private static IEnumerable<Issue> Inspect(ReviewCycle cycle, ReviewEntry[] entries,
        TeamDirectory.Roster roster, DateTimeOffset now)
    {
        if (cycle.State != CycleState.Draft || cycle.Course.ClosedAt != null)
            yield return new("INVALID_STATE", "Открыть сдачу можно только из черновика активного курса.", null);
        if (cycle.SubmissionDueAt <= now)
            yield return new("DEADLINE_EXPIRED", "Срок сдачи должен быть в будущем.", "deadlines.submissionDueAt");
        if (cycle.ReviewDueAt <= cycle.SubmissionDueAt)
            yield return new("INVALID_ORDER", "Рецензирование завершается после сдачи.", "deadlines.reviewDueAt");
        if (cycle.ReworkDueAt <= cycle.ReviewDueAt)
            yield return new("INVALID_ORDER", "Доработка завершается после рецензирования.", "deadlines.reworkDueAt");
        if (cycle.Criteria.Count is < 1 or > 5 || cycle.Criteria.Any(c => string.IsNullOrWhiteSpace(c.Title)))
            yield return new("INVALID_CRITERIA", "Заполните от одного до пяти критериев.", "criteria");
        if (entries.Length == 0)
            yield return new("MISSING_TEAMS", "Выберите команды.", "entries");

        for (var i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            var team = new TeamInfo(entry.TeamId, entry.Team.Name);
            if (!roster.ContainsTeam(entry.TeamId))
                yield return new("INVALID_TEAM", "Выберите команду курса.", $"entries[{i}].teamId");
            if (!roster.IsAuthor(entry.TeamId, entry.CoordinatorId))
                yield return new("INVALID_COORDINATOR", "Выберите активного участника команды.",
                    $"entries[{i}].coordinatorId", IssueTarget.Work, entry.Id, team);
            var reviewer = entry.Assignments.SingleOrDefault(a => a.EndedAt == null);
            if (reviewer == null || !roster.CanReview(entry.TeamId, reviewer.ReviewerId)
                || string.IsNullOrWhiteSpace(reviewer.Reason))
                yield return new("INVALID_REVIEWER", "Назначьте рецензента другой команды с основанием.",
                    $"entries[{i}].reviewerId", IssueTarget.Review, entry.Id, team);
        }
    }
}
