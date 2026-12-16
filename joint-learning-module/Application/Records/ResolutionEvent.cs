using Application.Enums;

namespace Application.Records;

internal sealed record ResolutionEvent(int Version, DisputeDecision Decision, string TeacherName,
    Guid? AssigneeId, DateTimeOffset? DueAt);
