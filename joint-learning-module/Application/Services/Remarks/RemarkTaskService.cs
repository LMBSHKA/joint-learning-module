using Application.DTO.Courses;
using Application.DTO.Remarks;
using Application.Enums;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Records;
using Application.Validation;
using Models.Exceptions;

namespace Application.Services.Remarks;

public sealed class RemarkTaskService(
    IUnitOfWork unitOfWork,
    IRemarkAccess access,
    IRemarkService remarks,
    IAuditTrail audit,
    TimeProvider clock) : IRemarkTaskService
{
    public async Task<AssigneeOptions> AssigneesAsync(Guid remarkId, CancellationToken ct)
    {
        var context = await access.RequireAssigneesAsync(remarkId, ct);
        return new AssigneeOptions(remarkId, context.Remark.Version,
            context.Roster.Authors(context.Entry.TeamId), context.Entry.Cycle.ReworkDueAt);
    }

    public async Task<RemarkCard> AcceptAsync(Guid remarkId, AcceptRemarkInput input, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockAssignmentsAsync(remarkId, ct);
        var context = await access.RequireDecisionAsync(remarkId, AllowedAction.AcceptRemark, input.ExpectedVersion, ct);
        var (entry, remark, _, _) = context;
        RemarkDecision.Accept(context, entry.CoordinatorId, input.AssigneeId, input.DueAt, clock.GetUtcNow());
        audit.Record(entry.Cycle.CourseId, entry.CoordinatorId, "remark", remarkId, "acceptRemark",
            new { remark.Version, remark.Task!.AssigneeId, remark.Task.DueAt, remark.Task.CreatedAt },
            fromState: "new", toState: "accepted");
        await RemarkDecision.SaveAsync(unitOfWork, remarkId, input.ExpectedVersion, ct);
        await transaction.CommitAsync(ct);
        return await remarks.GetAsync(remarkId, ct);
    }

    public async Task<RemarkCard> ReassignAsync(Guid remarkId, ReassignInput input, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockAssignmentsAsync(remarkId, ct);
        var context = await access.RequireDecisionAsync(remarkId, AllowedAction.ReassignTask, input.ExpectedVersion, ct);
        var (entry, remark, _, _) = context;
        var task = remark.Task!;
        if (!InputText.IsValid(input.Reason, 2000))
            throw DomainException.Invalid(new() { ["reason"] = ["Обоснуйте изменение в пределах 2000 символов."] });
        var dueAt = input.DueAt?.ToUniversalTime() ?? task.DueAt;
        var assignee = RemarkDecision.ValidateAssignment(context, input.AssigneeId ?? task.AssigneeId,
            dueAt, clock.GetUtcNow());
        if (assignee.Id == task.AssigneeId && dueAt == task.DueAt)
            throw DomainException.Invalid(new() { ["assigneeId"] = ["Измените исполнителя или срок задачи."] });

        var previous = new UserInfo(task.AssigneeId, task.Assignee.DisplayName);
        audit.Record(entry.Cycle.CourseId, entry.CoordinatorId, "remark", remarkId, "reassignTask",
            new ReassignmentEvent(remark.Version, entry.Coordinator.DisplayName, previous, assignee, task.DueAt, dueAt),
            reason: input.Reason.Trim());
        task.AssigneeId = assignee.Id;
        task.DueAt = dueAt;
        await RemarkDecision.SaveAsync(unitOfWork, remarkId, input.ExpectedVersion, ct);
        await transaction.CommitAsync(ct);
        return await remarks.GetAsync(remarkId, ct);
    }
}
