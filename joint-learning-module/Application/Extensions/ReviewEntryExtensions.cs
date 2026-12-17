using Models.Entities;
using Models.Enums;

namespace Application.Extensions;

internal static class ReviewEntryExtensions
{
    internal static IEnumerable<(Remark Remark, int Number)> NumberedRemarks(this ReviewEntry entry) =>
        entry.Remarks.OrderBy(r => r.PublishedAt).ThenBy(r => r.Id).Select((r, index) => (r, index + 1));

    internal static bool HasException(this ReviewEntry entry, IssueTarget target) =>
        entry.Exceptions.Any(e => e.TargetType == target);

    internal static ReviewerAssignment? ActiveAssignment(this ReviewEntry entry) =>
        entry.Assignments.SingleOrDefault(a => a.EndedAt == null);

    internal static ReviewerAssignment? CompletedAssignment(this ReviewEntry entry)
    {
        // A replacement transfers future rights but never takes credit for the pinned review.
        if (entry.ReviewVersionId == null || entry.ActiveAssignment() == null)
            return null;
        return entry.Assignments.SingleOrDefault(a => a.Completion?.WorkVersionId == entry.ReviewVersionId);
    }

    internal static ReviewCompletion? CurrentCompletion(this ReviewEntry entry) => entry.CompletedAssignment()?.Completion;
}
