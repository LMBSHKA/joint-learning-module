namespace Application.DTO.Remarks;

public sealed record ReassignInput(int ExpectedVersion, string Reason,
    Guid? AssigneeId = null, DateTimeOffset? DueAt = null);
