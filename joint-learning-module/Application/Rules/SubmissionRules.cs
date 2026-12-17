using Application.Extensions;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Rules;

internal static class SubmissionRules
{
    internal static bool CanSubmit(ReviewCycle cycle, ReviewEntry entry, bool hasVersions) =>
        cycle.ClosedAt == null && !entry.HasException(IssueTarget.Work) && cycle.State switch
        {
            CycleState.Submission => !hasVersions,
            CycleState.Rework => hasVersions && entry.ReviewVersionId.HasValue,
            _ => false
        };

    internal static void RequireOpen(ReviewEntry entry, Course course, bool hasVersions, DateTimeOffset now)
    {
        if (course.ClosedAt != null || !CanSubmit(entry.Cycle, entry, hasVersions))
            throw DomainException.Blocked();
        if (now >= CycleRules.NextDueAt(entry.Cycle))
            throw new DomainException("DEADLINE_EXPIRED", "Срок сдачи версии истёк.");
    }
}
