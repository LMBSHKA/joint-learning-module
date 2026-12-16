using Application.Enums;
using Application.Extensions;
using Application.Records;
using Models.Enums;

namespace Application.Rules;

internal static class RemarkRules
{
    internal static bool IsAuthor(VisibleRemark context, Guid actorId) =>
        context.Roles.Contains(Role.Reviewer) && context.Remark.AuthorId == actorId;

    internal static bool CanClarify(VisibleRemark context) =>
        context.Entry.Cycle.Course.ClosedAt == null &&
        context.Entry.Cycle.State is CycleState.Review or CycleState.Rework && context.Remark.IsOpen();
}
