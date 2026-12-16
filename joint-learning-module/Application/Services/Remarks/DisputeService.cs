using Application.DTO.Remarks;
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
    IAuditTrail audit) : IDisputeService
{
    public async Task<RemarkCard> DisputeAsync(Guid remarkId, DisputeInput input, CancellationToken ct)
    {
        var (entry, remark, _, _) = await access.RequireNewAsync(remarkId, input.ExpectedVersion, ct);
        if (!InputText.IsValid(input.Reason, 2000))
            throw DomainException.Invalid(new() { ["reason"] = ["Укажите причину возражения в пределах 2000 символов."] });

        remark.State = RemarkState.Disputed;
        audit.Record(entry.Cycle.CourseId, entry.CoordinatorId, "remark", remarkId, "disputeRemark",
            new DisputeEvent(remark.Version, entry.Coordinator.DisplayName),
            reason: input.Reason.Trim(), fromState: "new", toState: "disputed");
        await unitOfWork.SaveChangesAsync(ct);
        return await remarks.GetAsync(remarkId, ct);
    }
}
