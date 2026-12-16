using Models.Enums;

namespace Application.DTO.Cycles;

public sealed record CycleRef(Guid Id, CycleState State, int Version);
