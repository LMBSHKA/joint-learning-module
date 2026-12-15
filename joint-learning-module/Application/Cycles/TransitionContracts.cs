using Models;

namespace Application.Cycles;

public enum Transition { Start }
public enum IssueTarget { Work, Review, Remark }

public sealed record Counts(int Teams, int Submitted = 0, int ReviewsCompleted = 0, int Remarks = 0,
    int Open = 0, int Confirmed = 0, int Rejected = 0, int Exceptions = 0);
public sealed record Cycle(Guid Id, CycleState State, int Version, CourseInfo Course, AssignmentRef Assignment,
    Deadlines Deadlines, Criterion[] Criteria, EntrySummary[] Entries, Counts Counts, DateTimeOffset? NextDueAt,
    AllowedAction[] AllowedActions);
public sealed record Issue(string Code, string Message, string? Field, IssueTarget? TargetType = null,
    Guid? TargetId = null, TeamInfo? Team = null);
public sealed record CycleException(IssueTarget TargetType, Guid TargetId, TeamInfo Team, string Reason,
    DateTimeOffset CreatedAt);
public sealed record Readiness(CycleRef Cycle, Transition Action, bool CanProceed, Issue[] Blockers,
    Counts Counts, CycleException[] Exceptions, AllowedAction[] AllowedActions);
public sealed record StartInput(int ExpectedVersion);

public sealed class TransitionBlockedException(Issue[] blockers)
    : DomainException("TRANSITION_BLOCKED", "Исправьте настройки запуска.")
{
    public Issue[] Blockers { get; } = blockers;
}
