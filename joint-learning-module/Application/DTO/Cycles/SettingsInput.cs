namespace Application.DTO.Cycles;

public sealed record SettingsInput(Deadlines Deadlines, CriterionInput[] Criteria);
