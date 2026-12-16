namespace Application.DTO.Cycles;

public sealed record Deadlines(DateTimeOffset SubmissionDueAt, DateTimeOffset ReviewDueAt, DateTimeOffset ReworkDueAt);
