namespace Application.DTO.Cycles;

public sealed record UpdateSettings(int ExpectedVersion, Deadlines Deadlines, CriterionInput[] Criteria);
