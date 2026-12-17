namespace Application.DTO.Cycles;

public sealed record CycleHistory(CycleRef Cycle, HistoryItem[] Items);
