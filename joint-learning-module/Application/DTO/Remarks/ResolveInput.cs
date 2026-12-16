using Application.Enums;

namespace Application.DTO.Remarks;

public sealed record ResolveInput(int ExpectedVersion, DisputeDecision Decision, string Reason,
    Guid? AssigneeId = null, DateTimeOffset? DueAt = null);
