using Application.Enums;
using Application.Records;
using Models.Entities;
using Models.Enums;

namespace Application.Rules;

internal static class AttemptRules
{
    internal static bool IsAssignee(VisibleRemark context, Guid actorId) =>
        context.Roles.Contains(Role.Member) && context.Remark.Task?.AssigneeId == actorId;

    internal static bool CanSubmit(VisibleRemark context) =>
        context.Entry.Cycle is { State: CycleState.Rework, Course.ClosedAt: null, ClosedAt: null } &&
        context.Remark.State == RemarkState.Accepted && context.Remark.Task != null &&
        !context.Remark.Attempts.Any(a => a.State == AttemptState.Pending);

    internal static bool Expired(VisibleRemark context, DateTimeOffset now) =>
        now >= context.Entry.Cycle.ReworkDueAt || now >= context.Remark.Task!.DueAt;

    internal static IEnumerable<WorkVersion> EligibleVersions(VisibleRemark context)
    {
        var entry = context.Entry;
        var original = entry.Versions.Single(v => v.Id == context.Remark.WorkVersionId);
        return entry.Versions.Where(v => v.Number > original.Number && v.Artifact.State == ArtifactState.Ready &&
            v.Artifact.DeletedAt == null && v.Artifact.CourseId == entry.Cycle.CourseId &&
            v.Artifact.ReviewEntryId == entry.Id).OrderByDescending(v => v.Number);
    }
}
