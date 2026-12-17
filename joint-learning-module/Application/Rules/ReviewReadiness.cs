using Application.DTO.Cycles;
using Application.DTO.Teams;
using Application.Enums;
using Application.Extensions;
using Application.Interfaces.Storage;
using Application.Teams;
using Models.Entities;
using Models.Enums;

namespace Application.Rules;

internal static class ReviewReadiness
{
    internal static async Task<Issue[]> InspectAsync(ReviewCycle cycle, ReviewEntry[] entries, TeamRoster roster,
        IPdfStore store, CancellationToken ct)
    {
        if (cycle.State != CycleState.Submission || cycle.Course.ClosedAt != null)
            return [new("INVALID_STATE", "Открыть проверку можно только во время сдачи активного курса.", null)];
        if (entries.Length == 0)
            return [new("MISSING_TEAMS", "В цикле нет работ.", "entries")];

        var blockers = new List<Issue>();
        foreach (var entry in entries)
        {
            var team = new TeamInfo(entry.TeamId, entry.Team.Name);
            var reviewer = entry.ActiveAssignment();
            if (reviewer == null || !roster.CanReview(entry.TeamId, reviewer.ReviewerId))
                blockers.Add(new("INVALID_REVIEWER", "Нужен действующий рецензент из другой команды.",
                    null, IssueTarget.Review, entry.Id, team));

            var original = entry.Versions.SingleOrDefault(v => v.Number == 1);
            if (original == null)
            {
                if (!entry.HasException(IssueTarget.Work))
                    blockers.Add(new("MISSING_WORK", "Команда ещё не сдала работу.", null, IssueTarget.Work, entry.Id, team));
                continue;
            }

            if (await CheckFileAsync(cycle, original, team, store, ct) is { } issue)
                blockers.Add(issue);
        }
        return blockers.ToArray();
    }

    internal static async Task<Issue?> CheckFileAsync(ReviewCycle cycle, WorkVersion version, TeamInfo team,
        IPdfStore store, CancellationToken ct)
    {
        var artifact = version.Artifact;
        if (artifact.CourseId != cycle.CourseId || artifact.ReviewEntryId != version.ReviewEntryId ||
            artifact.State != ArtifactState.Ready || artifact.DeletedAt != null ||
            !await CanReadAsync(artifact, store, ct))
            return new("FILE_NOT_READY", "Сданный PDF недоступен для проверки.",
                null, IssueTarget.Work, version.ReviewEntryId, team);
        return null;
    }

    private static async Task<bool> CanReadAsync(Artifact artifact, IPdfStore store, CancellationToken ct)
    {
        try
        {
            await using var file = await store.OpenVerifiedAsync(artifact, ct);
            return true;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
