namespace Application.DTO.Cycles;

public sealed record EntryInput(Guid TeamId, Guid CoordinatorId, Guid ReviewerId, string Reason);
