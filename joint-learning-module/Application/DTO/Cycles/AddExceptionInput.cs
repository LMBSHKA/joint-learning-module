using Models.Enums;

namespace Application.DTO.Cycles;

public sealed record AddExceptionInput(int ExpectedVersion, IssueTarget TargetType, Guid TargetId, string Reason);
