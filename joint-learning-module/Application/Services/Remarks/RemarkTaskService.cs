using Application.DTO.Remarks;
using Application.Enums;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;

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
        var context = await access.RequireDecisionAsync(remarkId, Role.Coordinator, input.ExpectedVersion, ct);
        var (entry, remark, _, _) = context;
        RemarkDecision.Accept(context, entry.CoordinatorId, input.AssigneeId, input.DueAt, clock.GetUtcNow());
        audit.Record(entry.Cycle.CourseId, entry.CoordinatorId, "remark", remarkId, "acceptRemark",
            new { remark.Version, remark.Task!.AssigneeId, remark.Task.DueAt, remark.Task.CreatedAt },
            fromState: "new", toState: "accepted");
        await RemarkDecision.SaveAsync(unitOfWork, remarkId, input.ExpectedVersion, ct);
        return await remarks.GetAsync(remarkId, ct);
    }
}
