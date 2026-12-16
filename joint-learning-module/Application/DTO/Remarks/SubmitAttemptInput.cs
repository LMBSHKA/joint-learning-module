namespace Application.DTO.Remarks;

public sealed record SubmitAttemptInput(int ExpectedVersion, Guid WorkVersionId, string Location);
