namespace Application.DTO.Remarks;

public sealed record SubmittedAttempt(Guid Id, Guid RemarkId, int Version, Guid WorkVersionId, string Location,
    DateTimeOffset SubmittedAt);
