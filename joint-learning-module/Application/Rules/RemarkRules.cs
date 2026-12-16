using Application.Enums;
using Application.Extensions;
using Application.Records;
using Models.Enums;

namespace Application.Rules;

internal static class RemarkRules
{
    internal static bool IsAuthor(VisibleRemark context, Guid actorId) =>
        context.Roles.Contains(Role.Reviewer) && context.Remark.AuthorId == actorId;

    private static bool IsActive(VisibleRemark context) =>
        context.Entry.Cycle.Course.ClosedAt == null &&
        context.Entry.Cycle.State is CycleState.Review or CycleState.Rework;

    internal static bool CanClarify(VisibleRemark context) => IsActive(context) && context.Remark.IsOpen();

    internal static bool CanDecideNew(VisibleRemark context) =>
        IsActive(context) && context.Remark is { State: RemarkState.New, Task: null };

    internal static bool CanResolve(VisibleRemark context) =>
        IsActive(context) && context.Remark is { State: RemarkState.Disputed, Task: null };

    internal static bool CanManageTask(VisibleRemark context) =>
        context.Entry.Cycle is { State: CycleState.Rework, Course.ClosedAt: null, ClosedAt: null } &&
        context.Remark is { State: RemarkState.Accepted, Task: not null } &&
        !context.Remark.Attempts.Any(a => a.State == AttemptState.Pending);

    internal static AllowedAction[] Actions(VisibleRemark context, Guid actorId, DateTimeOffset now)
    {
        if (now >= CycleRules.NextDueAt(context.Entry.Cycle))
            return [];
        var actions = new List<AllowedAction>();
        if (IsAuthor(context, actorId) && CanClarify(context))
            actions.Add(AllowedAction.ClarifyRemark);
        if (context.Roles.Contains(Role.Coordinator) && CanDecideNew(context))
            actions.AddRange([AllowedAction.GetAssignees, AllowedAction.AcceptRemark, AllowedAction.DisputeRemark]);
        if (context.Roles.Contains(Role.Teacher) && CanResolve(context))
            actions.AddRange([AllowedAction.GetAssignees, AllowedAction.ResolveDispute]);
        if (context.Roles.Contains(Role.Coordinator) && CanManageTask(context))
            actions.AddRange([AllowedAction.GetAssignees, AllowedAction.ReassignTask]);
        if (context.Roles.Contains(Role.Teacher) && CanManageTask(context))
            actions.Add(AllowedAction.WithdrawRemark);
        if (AttemptRules.IsAssignee(context, actorId) && CanManageTask(context) &&
            !AttemptRules.Expired(context, now) && AttemptRules.EligibleVersions(context).Any())
            actions.Add(AllowedAction.SubmitAttempt);
        if (context.Remark.Attempts.Any(a => AttemptRules.CanDecide(context, a) &&
            AttemptRules.IsIndependentReviewer(context, a, actorId)))
            actions.AddRange([AllowedAction.ConfirmAttempt, AllowedAction.ReturnAttempt]);
        return actions.ToArray();
    }
}
