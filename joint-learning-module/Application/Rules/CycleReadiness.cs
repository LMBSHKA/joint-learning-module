using Application.DTO.Cycles;
using Application.DTO.Teams;
using Application.Enums;
using Application.Extensions;
using Application.Teams;
using Models.Entities;
using Models.Enums;

namespace Application.Rules;

internal static class CycleReadiness
{
    internal static IEnumerable<Issue> Inspect(ReviewCycle cycle, ReviewEntry[] entries,
        TeamRoster roster, DateTimeOffset now)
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
            var reviewer = entry.ActiveAssignment();
            if (reviewer == null || !roster.CanReview(entry.TeamId, reviewer.ReviewerId)
                || string.IsNullOrWhiteSpace(reviewer.Reason))
                yield return new("INVALID_REVIEWER", "Назначьте рецензента другой команды с основанием.",
                    $"entries[{i}].reviewerId", IssueTarget.Review, entry.Id, team);
        }
    }
}
