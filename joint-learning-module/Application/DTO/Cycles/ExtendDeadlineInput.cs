namespace Application.DTO.Cycles;

public sealed record ExtendDeadlineInput(int ExpectedVersion, DateTimeOffset DueAt, string Reason);
