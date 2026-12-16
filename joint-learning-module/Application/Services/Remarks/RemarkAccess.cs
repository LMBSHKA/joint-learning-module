using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Records;
using Application.Rules;
using Models.Exceptions;

namespace Application.Services.Remarks;

public sealed class RemarkAccess(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    ITeamDirectory directory) : IRemarkAccess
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
}
