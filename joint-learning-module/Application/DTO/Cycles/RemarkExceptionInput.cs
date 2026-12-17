namespace Application.DTO.Cycles;

public sealed record RemarkExceptionInput(Guid RemarkId, int ExpectedVersion, string Reason);
