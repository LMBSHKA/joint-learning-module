using Application.DTO.Cycles;
using Application.DTO.Teams;
using Application.Enums;
using Application.Extensions;
using Application.Interfaces.Storage;
using Models.Entities;
using Models.Enums;

namespace Application.Rules;

internal static class CompletionReadiness
{
    internal static async Task<Issue[]> InspectAsync(ReviewCycle cycle, ReviewEntry[] entries, Transition action,
        IPdfStore store, CancellationToken ct)
    {
        var requiredState = action == Transition.OpenRework ? CycleState.Review : CycleState.Rework;
        if (cycle.State != requiredState || cycle.Course.ClosedAt != null || cycle.ClosedAt != null)
            return [new("INVALID_STATE", "Переход недоступен на текущем этапе или курс закрыт.", null)];
        if (entries.Length == 0)
            return [new("MISSING_TEAMS", "В цикле нет работ.", "entries")];

        var blockers = new List<Issue>();
        var hasExceptions = entries.Any(e => e.Exceptions.Count != 0);
        if (action == Transition.Close && hasExceptions)
            blockers.Add(new("EXCEPTIONS_EXIST", "Для цикла с исключениями обычное закрытие недоступно.", null));
        if (action == Transition.CloseWithExceptions && !hasExceptions &&
            !entries.Any(e => e.Remarks.Any(r => r.IsOpen())))
            blockers.Add(new("NO_EXCEPTIONS", "Исключений нет. Завершите цикл обычным способом.", null));
        foreach (var entry in entries)
        {
            var team = new TeamInfo(entry.TeamId, entry.Team.Name);
            var pinned = entry.Versions.SingleOrDefault(v => v.Id == entry.ReviewVersionId);
            if (pinned == null && !entry.HasException(IssueTarget.Work))
                blockers.Add(new("MISSING_WORK", "Нет закреплённой версии работы.", null,
                    IssueTarget.Work, entry.Id, team));
            else if (pinned != null && action is Transition.Close or Transition.CloseWithExceptions &&
                await ReviewReadiness.CheckFileAsync(cycle, pinned, team, store, ct) is { } issue)
                blockers.Add(issue);
            if (entry.CurrentCompletion() == null && !entry.HasException(IssueTarget.Review))
                blockers.Add(new("MISSING_REVIEW", "Рецензент ещё не завершил проверку.", null,
                    IssueTarget.Review, entry.Id, team));
            if (action == Transition.Close)
                foreach (var remark in entry.Remarks.Where(r => r.IsOpen()).OrderBy(r => r.PublishedAt).ThenBy(r => r.Id))
                    blockers.Add(new("OPEN_REMARK", "Замечание ещё не закрыто.", null,
                        IssueTarget.Remark, remark.Id, team));
        }
        return blockers.ToArray();
    }
}
