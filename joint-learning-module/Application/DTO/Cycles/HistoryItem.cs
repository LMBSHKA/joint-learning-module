using Application.DTO.Courses;
using Application.DTO.Teams;
using Application.Enums;
using Models.Enums;

namespace Application.DTO.Cycles;

public sealed record HistoryItem(Guid Id, DateTimeOffset CreatedAt, UserInfo? Actor, string Action,
    Guid? EntryId, TeamInfo? Team, Guid? RemarkId, int? RemarkNumber, string? FromState, string? ToState, string? Reason)
{
    public string? Text { get; init; }
    public Guid? WorkVersionId { get; init; }
    public int? VersionNumber { get; init; }
    public bool? NoRemarks { get; init; }
    public Guid? AttemptId { get; init; }
    public DisputeDecision? Decision { get; init; }
    public IssueTarget? ExceptionTarget { get; init; }
    public AssignmentRole? Role { get; init; }
    public UserInfo? PreviousUser { get; init; }
    public UserInfo? CurrentUser { get; init; }
    public CycleState? Stage { get; init; }
    public DateTimeOffset? PreviousDueAt { get; init; }
    public DateTimeOffset? DueAt { get; init; }
}
