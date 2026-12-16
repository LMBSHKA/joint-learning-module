using Application.DTO.Courses;
using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.DTO.Remarks;
using Application.Extensions;
using Models.Entities;
using Models.Enums;

namespace Application.Mapping;

internal static class RemarkMapping
{
    internal static SubmittedAttempt ToSubmission(this CorrectionAttempt attempt) =>
        new(attempt.Id, attempt.RemarkId, attempt.ExpectedVersion + 1, attempt.WorkVersionId, attempt.Location,
            attempt.SubmittedAt);

    internal static AttemptInfo[] ToAttempts(this Remark remark, ReviewEntry entry) =>
        remark.Attempts.OrderBy(a => a.SubmittedAt).ThenBy(a => a.Id)
            .Select((a, index) => new AttemptInfo(a.Id, index + 1, a.WorkVersionId,
                entry.Versions.Single(v => v.Id == a.WorkVersionId).Number, a.Location,
                new UserInfo(a.AuthorId, a.Author.DisplayName), a.SubmittedAt, a.State,
                a.ReviewerAssignment?.Reviewer is { } reviewer ? new UserInfo(reviewer.Id, reviewer.DisplayName) : null,
                a.DecidedAt, a.ReturnReason)).ToArray();

    private static UserInfo ToAssignee(this RemarkTask task) => new(task.AssigneeId, task.Assignee.DisplayName);

    private static bool IsOverdue(this Remark remark, DateTimeOffset now) =>
        remark.State == RemarkState.Accepted && now >= remark.Task?.DueAt;

    internal static RemarkTaskInfo? ToTask(this Remark remark, DateTimeOffset now, TaskChange? firstChange)
    {
        var task = remark.Task;
        if (task == null)
            return null;
        var assignee = task.ToAssignee();
        return new RemarkTaskInfo(task.Id, assignee, task.DueAt, task.CreatedAt, remark.IsOverdue(now),
            task.CreatedBy, firstChange?.PreviousAssignee ?? assignee, firstChange?.PreviousDueAt ?? task.DueAt,
            remark.HasActiveTask());
    }

    internal static RemarkSummary[] ToRemarks(this ReviewEntry entry, DateTimeOffset now) =>
        entry.Remarks.OrderBy(r => r.PublishedAt).ThenBy(r => r.Id)
            .Select((r, index) =>
            {
                var task = r.Task;
                return new RemarkSummary(r.Id, index + 1, r.State,
                    new Criterion(r.CriterionId, r.Criterion.Position, r.Criterion.Title, r.Criterion.Description),
                    r.Problem, task?.ToAssignee(), task?.DueAt, r.IsOverdue(now), r.HasActiveTask());
            }).ToArray();
}
