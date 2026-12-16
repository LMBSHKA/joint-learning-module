using Application.Enums;

namespace Application.DTO.Entries;

public sealed record ReplacementInput(int ExpectedVersion, AssignmentRole Role, Guid UserId, string Reason);
