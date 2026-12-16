using Application.Enums;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Records;
using Application.Rules;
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

    public async Task<VisibleRemark> RequireNewAsync(Guid remarkId, int? expectedVersion, CancellationToken ct)
    {
        var context = await RequireVisibleAsync(remarkId, forUpdate: expectedVersion.HasValue, ct);
        if (!context.Roles.Contains(Role.Coordinator))
            throw DomainException.Forbidden();
        if (expectedVersion.HasValue)
            context.Remark.Advance(expectedVersion.Value);
        if (!RemarkRules.CanDecideNew(context))
            throw DomainException.Blocked();
        if (clock.GetUtcNow() >= CycleRules.NextDueAt(context.Entry.Cycle))
            throw new DomainException("DEADLINE_EXPIRED", "Срок этапа истёк.");
        return context;
    }
}
