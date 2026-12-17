namespace Application.DTO.Cycles;

public sealed record CancelInput(int ExpectedVersion, string Reason);
