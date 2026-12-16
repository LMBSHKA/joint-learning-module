using Application.DTO.Courses;
using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.Enums;

namespace Application.DTO.Remarks;

public sealed record RemarkCard(RemarkSummary Remark, int Version, EntrySummary Entry, CycleRef Cycle,
    Guid ReviewVersionId, UserInfo Author, string Justification, DateTimeOffset PublishedAt,
    Clarification[] Clarifications, DisputeInfo? Dispute, ResolutionInfo? Resolution, WithdrawalInfo? Withdrawal,
    RemarkTaskInfo? Task, TaskChange[] TaskChanges, WorkVersionInfo[] AvailableVersions, AttemptInfo[] Attempts,
    AllowedAction[] AllowedActions);
