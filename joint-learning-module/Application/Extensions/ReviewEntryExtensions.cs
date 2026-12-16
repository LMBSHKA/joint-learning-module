using Models.Entities;

namespace Application.Extensions;

internal static class ReviewEntryExtensions
{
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
