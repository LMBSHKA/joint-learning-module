using Models.Entities;

namespace Application.Extensions;

internal static class ReviewEntryExtensions
{
    internal static ReviewerAssignment? ActiveAssignment(this ReviewEntry entry) =>
        entry.Assignments.SingleOrDefault(a => a.EndedAt == null);

    internal static ReviewCompletion? CurrentCompletion(this ReviewEntry entry)
    {
        var completion = entry.ActiveAssignment()?.Completion;
        return completion?.WorkVersionId == entry.ReviewVersionId ? completion : null;
    }
}
