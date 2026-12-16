namespace Application.DTO.Remarks;

public sealed record PublishRemarkInput(int ExpectedVersion, Guid CriterionId, string Problem, string Justification);
