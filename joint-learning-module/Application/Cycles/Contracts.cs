using System.ComponentModel.DataAnnotations;
using Models;

namespace Application.Cycles;

public enum Role { Teacher, Member, Coordinator, Reviewer, Assignee }
public enum ReviewState { NotStarted, Open, Completed, CompletedWithoutRemarks, Excluded }

public sealed record Deadlines(DateTimeOffset SubmissionDueAt, DateTimeOffset ReviewDueAt, DateTimeOffset ReworkDueAt);
public sealed record CriterionInput([Range(1, 5)] int Position, string Title, string? Description = null);
public sealed record SettingsInput(Deadlines Deadlines, CriterionInput[] Criteria);
public sealed record UpdateSettings(int ExpectedVersion, Deadlines Deadlines, CriterionInput[] Criteria);
public sealed record Criterion(Guid Id, int Position, string Title, string? Description);
public sealed record EntrySummary(Guid Id, int Version, TeamInfo Team, UserInfo Coordinator,
    UserInfo? Reviewer, TeamInfo? ReviewerTeam, string? AssignmentReason, Role[] Roles,
    Guid? ReviewVersionId, int? LatestVersionNumber, ReviewState ReviewState, int RemarkCount,
    AllowedAction[] AllowedActions);

public sealed record Settings(CycleRef Cycle, CourseInfo Course, AssignmentRef Assignment,
    Deadlines Deadlines, Criterion[] Criteria, EntrySummary[] Entries, AllowedAction[] AllowedActions);

internal static class CycleMapping
{
    internal static CycleRef ToRef(this ReviewCycle cycle) => new(cycle.Id, cycle.State, cycle.Version);

    internal static Deadlines ToDeadlines(this ReviewCycle cycle) =>
        new(cycle.SubmissionDueAt, cycle.ReviewDueAt, cycle.ReworkDueAt);

    internal static Criterion[] ToCriteria(this ReviewCycle cycle) =>
        cycle.Criteria.OrderBy(c => c.Position)
            .Select(c => new Criterion(c.Id, c.Position, c.Title, c.Description)).ToArray();

    internal static Settings ToSettings(this ReviewCycle cycle, EntrySummary[] entries) =>
        new(cycle.ToRef(), cycle.Course.ToInfo(), cycle.Assignment.ToRef(), cycle.ToDeadlines(),
            cycle.ToCriteria(), entries, cycle.State == CycleState.Draft && cycle.Course.ClosedAt == null
                ? [AllowedAction.EditSettings, AllowedAction.EditEntries, AllowedAction.CheckReadiness] : []);
}
