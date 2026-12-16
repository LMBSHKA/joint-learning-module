using Models.Entities;

namespace Application.Extensions;

internal static class ReviewEntryExtensions
{
    internal static ReviewerAssignment? ActiveAssignment(this ReviewEntry entry) =>
        entry.Assignments.SingleOrDefault(a => a.EndedAt == null);
}
