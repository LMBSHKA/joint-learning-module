namespace Application.DTO.Entries;

public sealed record CompleteReviewInput(int ExpectedVersion, bool? NoRemarks = null);
