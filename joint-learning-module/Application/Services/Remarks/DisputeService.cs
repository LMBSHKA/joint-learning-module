using Application.DTO.Remarks;
using Application.Enums;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Records;
using Application.Validation;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Remarks;

public sealed class DisputeService(
    IUnitOfWork unitOfWork,
    IRemarkAccess access,
    IRemarkService remarks,
    ICourseAccessService courseAccess,
    IAuditTrail audit,
    TimeProvider clock) : IDisputeService
{
    public async Task<RemarkCard> DisputeAsync(Guid remarkId, DisputeInput input, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockForRemarkAsync(remarkId, ct);
        var (entry, remark, _, _) = await access.RequireDecisionAsync(remarkId, AllowedAction.DisputeRemark,
            input.ExpectedVersion, ct);
        if (!InputText.IsValid(input.Reason, 2000))
            throw DomainException.Invalid(new() { ["reason"] = ["Укажите причину возражения в пределах 2000 символов."] });

        remark.State = RemarkState.Disputed;
        audit.Record(entry.Cycle.CourseId, entry.CoordinatorId, "remark", remarkId, "disputeRemark",
            new DisputeEvent(remark.Version, entry.Coordinator.DisplayName),
            reason: input.Reason.Trim(), fromState: "new", toState: "disputed");
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await remarks.GetAsync(remarkId, ct);
    }

    public async Task<RemarkCard> ResolveAsync(Guid remarkId, ResolveInput input, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockForRemarkAsync(remarkId, ct);
        var context = await access.RequireDecisionAsync(remarkId, AllowedAction.ResolveDispute, input.ExpectedVersion, ct);
        if (!InputText.IsValid(input.Reason, 2000))
            throw DomainException.Invalid(new() { ["reason"] = ["Обоснуйте решение в пределах 2000 символов."] });

        var teacher = courseAccess.Current;
        var remark = context.Remark;
        if (input.Decision == DisputeDecision.Accept)
            RemarkDecision.Accept(context, teacher.Id, input.AssigneeId, input.DueAt, clock.GetUtcNow());
        else
        {
            var errors = new Dictionary<string, string[]>();
            if (input.AssigneeId.HasValue)
                errors["assigneeId"] = ["При отклонении исполнитель не назначается."];
            if (input.DueAt.HasValue)
                errors["dueAt"] = ["При отклонении срок не назначается."];
            if (errors.Count != 0)
                throw DomainException.Invalid(errors);
            remark.State = RemarkState.Rejected;
        }

        audit.Record(context.Entry.Cycle.CourseId, teacher.Id, "remark", remarkId, "resolveDispute",
            new ResolutionEvent(remark.Version, input.Decision, teacher.DisplayName, remark.Task?.AssigneeId,
                remark.Task?.DueAt), reason: input.Reason.Trim(), fromState: "disputed",
            toState: input.Decision == DisputeDecision.Accept ? "accepted" : "rejected");
        await RemarkDecision.SaveAsync(unitOfWork, remarkId, input.ExpectedVersion, ct);
        await transaction.CommitAsync(ct);
        return await remarks.GetAsync(remarkId, ct);
    }
}
