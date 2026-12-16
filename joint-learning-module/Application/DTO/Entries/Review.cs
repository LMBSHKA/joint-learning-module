using Application.DTO.Cycles;

namespace Application.DTO.Entries;

public sealed record Review(EntrySummary Entry, CycleRef Cycle, Deadlines Deadlines, Criterion[] Criteria,
    WorkVersionInfo ReviewVersion, RemarkSummary[] Remarks, DateTimeOffset? CompletedAt, bool? NoRemarks);
