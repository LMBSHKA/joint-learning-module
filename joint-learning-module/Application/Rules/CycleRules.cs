using Application.Enums;
using Application.Teams;
using Models.Entities;
using Models.Enums;

namespace Application.Rules;

internal static class CycleRules
{
    internal static DateTimeOffset? NextDueAt(ReviewCycle cycle) =>
        cycle.State switch
        {
            CycleState.Submission => cycle.SubmissionDueAt,
            CycleState.Review => cycle.ReviewDueAt,
            _ => null
        };

    internal static AllowedAction[] Actions(CycleState state, Course course, CourseRole role) =>
        (role, course.ClosedAt, state) switch
        {
            (CourseRole.Teacher, null, CycleState.Draft) =>
                [AllowedAction.EditSettings, AllowedAction.EditEntries, AllowedAction.CheckReadiness],
            (CourseRole.Teacher, null, CycleState.Submission) => [AllowedAction.CheckReadiness],
            _ => []
        };

    internal static Role[] Roles(ReviewCycle cycle, ReviewEntry entry, CourseMembership member,
        TeamRoster roster)
    {
        if (member.Role == CourseRole.Teacher)
            return [Role.Teacher];
        if (cycle.State == CycleState.Draft)
            return [];
        if (roster.IsAuthor(entry.TeamId, member.UserId))
            return entry.CoordinatorId == member.UserId ? [Role.Member, Role.Coordinator] : [Role.Member];
        if (roster.CanReview(entry.TeamId, member.UserId)
            && entry.Assignments.Any(a => a.EndedAt == null && a.ReviewerId == member.UserId))
            return [Role.Reviewer];
        return [];
    }

    internal static bool CanViewEntry(Role[] roles, CycleState state, Guid? reviewVersionId) =>
        roles.Contains(Role.Teacher) || roles.Contains(Role.Member) ||
        (roles.Contains(Role.Reviewer) && state is not (CycleState.Draft or CycleState.Submission)
            && reviewVersionId.HasValue);
}
