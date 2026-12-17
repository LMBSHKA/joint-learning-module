using Application.DTO.Courses;
using Application.Enums;

namespace Application.DTO.Cycles;

public sealed record CycleResult(CycleRef Cycle, AssignmentRef Assignment, Counts Counts, EntrySummary[] Entries,
    CycleException[] Exceptions, DateTimeOffset? ClosedAt, string? CancellationReason, AllowedAction[] AllowedActions);
