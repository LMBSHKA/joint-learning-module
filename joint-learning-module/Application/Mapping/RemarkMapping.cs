using Application.DTO.Courses;
using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.DTO.Remarks;
using Models.Entities;
using Models.Enums;

namespace Application.Mapping;

internal static class RemarkMapping
{
    internal static RemarkTaskInfo? ToTask(this Remark remark, DateTimeOffset now)
    {
        var task = remark.Task;
        if (task == null)
            return null;
        return new RemarkTaskInfo(task.Id, new UserInfo(task.AssigneeId, task.Assignee.DisplayName),
            task.DueAt, task.CreatedAt, remark.State == RemarkState.Accepted && now >= task.DueAt);
    }

    internal static RemarkSummary[] ToRemarks(this ReviewEntry entry, DateTimeOffset now) =>
        entry.Remarks.OrderBy(r => r.PublishedAt).ThenBy(r => r.Id)
            .Select((r, index) =>
            {
                var task = r.ToTask(now);
                return new RemarkSummary(r.Id, index + 1, r.State,
                    new Criterion(r.CriterionId, r.Criterion.Position, r.Criterion.Title, r.Criterion.Description),
                    r.Problem, task?.Assignee, task?.DueAt, task?.IsOverdue ?? false);
            }).ToArray();
}
