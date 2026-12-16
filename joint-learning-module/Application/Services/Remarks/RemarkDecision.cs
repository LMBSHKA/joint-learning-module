using Application.DTO.Courses;
using Application.Exceptions;
using Application.Interfaces.Persistence;
using Application.Records;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Remarks;

internal static class RemarkDecision
{
    internal static UserInfo ValidateAssignment(VisibleRemark context, Guid? assigneeId, DateTimeOffset? dueAt,
        DateTimeOffset now)
    {
        var (entry, _, roster, _) = context;
        var assignee = roster.Authors(entry.TeamId).SingleOrDefault(u => u.Id == assigneeId);
        var errors = new Dictionary<string, string[]>();
        if (assignee == null)
            errors["assigneeId"] = ["Выберите действующего участника команды авторов."];
        if (!dueAt.HasValue || dueAt <= now || dueAt > entry.Cycle.ReworkDueAt)
            errors["dueAt"] = ["Укажите будущий срок не позже окончания доработки."];
        if (errors.Count != 0)
            throw DomainException.Invalid(errors);
        return assignee!;
    }

    internal static void Accept(VisibleRemark context, Guid actorId, Guid? assigneeId, DateTimeOffset? dueAt,
        DateTimeOffset now)
    {
        var assignee = ValidateAssignment(context, assigneeId, dueAt, now);
        var remark = context.Remark;
        remark.State = RemarkState.Accepted;
        remark.Task = new RemarkTask
        {
            RemarkId = remark.Id,
            AssigneeId = assignee.Id,
            DueAt = dueAt!.Value.ToUniversalTime(),
            CreatedBy = actorId,
            CreatedAt = now
        };
    }

    internal static async Task SaveAsync(IUnitOfWork unitOfWork, Guid remarkId, int expectedVersion, CancellationToken ct)
    {
        try
        {
            // EF commits the decision, audit event and optional task in one transaction.
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (PersistenceException)
        {
            var current = await unitOfWork.Remarks.GetByIdAsync(remarkId, ct);
            if (current != null && current.Version != expectedVersion)
                throw DomainException.Conflict(current.Version);
            throw;
        }
    }
}
