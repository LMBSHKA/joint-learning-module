namespace Application.DTO.Cycles;

public sealed record CycleQueue(CycleRef Cycle, Deadlines Deadlines, DateTimeOffset? NextDueAt, QueueEntry[] Entries);
