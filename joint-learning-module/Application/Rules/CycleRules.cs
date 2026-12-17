using Application.Enums;
using Application.Extensions;
using Application.Teams;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Rules;

internal static class CycleRules
{
    internal static DateTimeOffset? NextDueAt(ReviewCycle cycle) =>
        cycle.State switch
        {
            CycleState.Submission => cycle.SubmissionDueAt,
            CycleState.Review => cycle.ReviewDueAt,
            CycleState.Rework => cycle.ReworkDueAt,
            _ => null
        };

    internal static bool InDeadlineOrder(ReviewCycle cycle, DateTimeOffset dueAt) =>
        cycle.State switch
        {
            CycleState.Submission => dueAt < cycle.ReviewDueAt.ToMicrosecondPrecision() &&
                cycle.ReviewDueAt < cycle.ReworkDueAt,
            CycleState.Review => cycle.SubmissionDueAt < dueAt && dueAt < cycle.ReworkDueAt.ToMicrosecondPrecision(),
            CycleState.Rework => cycle.SubmissionDueAt < cycle.ReviewDueAt && cycle.ReviewDueAt < dueAt,
            _ => false
        };

    internal static AllowedAction[] Actions(ReviewCycle cycle, Course course, CourseRole role, DateTimeOffset now)
    {
        if (cycle.State is CycleState.Completed or CycleState.CompletedWithExceptions or CycleState.Cancelled)
            return [AllowedAction.ViewResult];
        if (role != CourseRole.Teacher || course.ClosedAt != null || cycle.ClosedAt != null)
            return [];
        if (cycle.State == CycleState.Draft)
            return [AllowedAction.EditSettings, AllowedAction.EditEntries, AllowedAction.CheckReadiness];
        if (NextDueAt(cycle) is not { } current)
            return [];

        var actions = new List<AllowedAction> { AllowedAction.CheckReadiness };
        // Offer an extension only if there is room for a later timestamp before the next stage.
        var lower = (current > now ? current : now).ToMicrosecondPrecision();
        if (lower < DateTimeOffset.MaxValue.ToMicrosecondPrecision() &&
            InDeadlineOrder(cycle, lower.AddTicks(TimeSpan.TicksPerMicrosecond)))
            actions.Add(AllowedAction.ExtendDeadline);
        if (cycle.State == CycleState.Rework)
            actions.Add(AllowedAction.ViewResult);
        actions.Add(AllowedAction.Cancel);
        return actions.ToArray();
    }

    internal static Role[] Roles(ReviewCycle cycle, ReviewEntry entry, CourseMembership member,
        TeamRoster roster)
    {
        if (member.Role == CourseRole.Teacher)
            return [Role.Teacher];
        if (cycle.State == CycleState.Draft)
            return [];
        if (roster.IsAuthor(entry.TeamId, member.UserId))
        {
            var roles = new List<Role> { Role.Member };
            if (entry.CoordinatorId == member.UserId)
                roles.Add(Role.Coordinator);
            if (entry.Remarks.Any(r => r.Task?.AssigneeId == member.UserId && r.HasActiveTask()))
                roles.Add(Role.Assignee);
            return roles.ToArray();
        }
        if (cycle.State == CycleState.Cancelled && entry.ReviewVersionId == null)
            return [];
        if (!entry.HasException(IssueTarget.Work) && roster.CanReview(entry.TeamId, member.UserId)
            && entry.Assignments.Any(a => a.EndedAt == null && a.ReviewerId == member.UserId))
            return [Role.Reviewer];
        return [];
    }

    internal static bool CanViewReview(Role[] roles, CycleState state, Guid? reviewVersionId) =>
        roles.Contains(Role.Reviewer) && state is not (CycleState.Draft or CycleState.Submission)
            && reviewVersionId.HasValue;

    internal static bool CanCompleteReview(ReviewCycle cycle, ReviewEntry entry) =>
        cycle.State == CycleState.Review && cycle.Course.ClosedAt == null && entry.ReviewVersionId.HasValue
            && !entry.HasException(IssueTarget.Review)
            && entry.ActiveAssignment() != null && entry.CurrentCompletion() == null;

    internal static bool IsActive(ReviewCycle cycle) =>
        cycle.Course.ClosedAt == null && cycle.ClosedAt == null &&
        cycle.State is CycleState.Submission or CycleState.Review or CycleState.Rework;

    internal static IssueTarget? MissingTarget(ReviewCycle cycle, ReviewEntry entry)
    {
        if (cycle.Course.ClosedAt != null || cycle.ClosedAt != null)
            return null;
        return cycle.State switch
        {
            CycleState.Submission when entry.Versions.Count == 0 && !entry.HasException(IssueTarget.Work) =>
                IssueTarget.Work,
            CycleState.Review when !entry.Assignments.Any(a => a.Completion != null) &&
                !entry.HasException(IssueTarget.Review) => IssueTarget.Review,
            _ => null
        };
    }

    internal static void AdvanceReview(ReviewEntry entry, int expectedVersion, DateTimeOffset now)
    {
        entry.Advance(expectedVersion);
        if (!CanCompleteReview(entry.Cycle, entry))
            throw DomainException.Blocked();
        if (now >= entry.Cycle.ReviewDueAt)
            throw new DomainException("DEADLINE_EXPIRED", "Срок рецензирования истёк.");
    }

    internal static bool CanViewEntry(Role[] roles, CycleState state, Guid? reviewVersionId) =>
        roles.Contains(Role.Teacher) || roles.Contains(Role.Member) ||
        CanViewReview(roles, state, reviewVersionId);
}
