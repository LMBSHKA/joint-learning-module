using Application.DTO.Entries;

namespace Application.DTO.Cycles;

public sealed record QueueEntry(EntrySummary Entry, DateTimeOffset? CompletedAt, bool? NoRemarks,
    RemarkSummary[] Remarks);
