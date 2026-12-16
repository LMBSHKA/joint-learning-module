namespace Application.DTO.Remarks;

public sealed record AcceptRemarkInput(int ExpectedVersion, Guid AssigneeId, DateTimeOffset DueAt);
