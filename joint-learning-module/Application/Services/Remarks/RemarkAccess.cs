using Application.Enums;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Records;
using Application.Rules;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Remarks;

public sealed class RemarkAccess(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    ITeamDirectory directory,
    TimeProvider clock) : IRemarkAccess
{
    public async Task<VisibleRemark> RequireVisibleAsync(Guid remarkId, bool forUpdate, CancellationToken ct)
    {
        var entry = await unitOfWork.ReviewEntries.FindForRemarkAsync(remarkId, forUpdate, ct)
            ?? throw DomainException.NotFound();
        var cycle = entry.Cycle;
        var member = await access.RequireAsync(cycle.CourseId, ct);
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var roles = CycleRules.Roles(cycle, entry, member, roster);
        if (!CycleRules.CanViewEntry(roles, cycle.State, entry.ReviewVersionId))
            throw DomainException.NotFound();
        return new VisibleRemark(entry, entry.Remarks.Single(r => r.Id == remarkId), roster, roles);
    }

    public async Task<VisibleRemark> RequireDecisionAsync(Guid remarkId, AllowedAction action,
        int expectedVersion, CancellationToken ct)
    {
        var context = await RequireVisibleAsync(remarkId, forUpdate: true, ct);
        RequireDecision(context, action, expectedVersion);
        return context;
    }

    public async Task<VisibleRemark> RequireAssigneesAsync(Guid remarkId, CancellationToken ct)
    {
        var context = await RequireVisibleAsync(remarkId, forUpdate: false, ct);
        var action = context.Remark.State switch
        {
            RemarkState.Disputed => AllowedAction.ResolveDispute,
            RemarkState.Accepted => AllowedAction.ReassignTask,
            _ => AllowedAction.AcceptRemark
        };
        RequireDecision(context, action, null);
        return context;
    }

    private void RequireDecision(VisibleRemark context, AllowedAction action, int? expectedVersion)
    {
        var role = action is AllowedAction.ResolveDispute or AllowedAction.WithdrawRemark
            ? Role.Teacher : Role.Coordinator;
        if (!context.Roles.Contains(role))
            throw DomainException.Forbidden();
        if (expectedVersion.HasValue)
            context.Remark.Advance(expectedVersion.Value);
        var allowed = action switch
        {
            AllowedAction.AcceptRemark or AllowedAction.DisputeRemark => RemarkRules.CanDecideNew(context),
            AllowedAction.ResolveDispute => RemarkRules.CanResolve(context),
            AllowedAction.ReassignTask or AllowedAction.WithdrawRemark => RemarkRules.CanManageTask(context),
            _ => false
        };
        if (!allowed)
            throw DomainException.Blocked();
        if (clock.GetUtcNow() >= CycleRules.NextDueAt(context.Entry.Cycle))
            throw new DomainException("DEADLINE_EXPIRED", "Срок этапа истёк.");
    }
}
