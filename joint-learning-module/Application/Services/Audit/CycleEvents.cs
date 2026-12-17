using Application.DTO.Cycles;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Mapping;
using Application.Rules;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Audit;

public sealed class CycleEvents(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    ITeamDirectory directory) : ICycleEvents
{
    public async Task<CycleHistory> HistoryAsync(Guid cycleId, Guid? entryId, Guid? remarkId, CancellationToken ct)
    {
        // A replacement may commit between checking assignments and reading the audit log.
        await using var snapshot = await unitOfWork.BeginReadSnapshotAsync(ct);
        var cycle = await unitOfWork.ReviewCycles.FindWithDetailsAsync(cycleId, ct)
            ?? throw DomainException.NotFound();
        var member = await access.RequireAsync(cycle.CourseId, ct);
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var entries = await unitOfWork.ReviewEntries.ListForCycleAsync(cycleId, ct);
        var visible = entries.Where(entry =>
        {
            var roles = CycleRules.Roles(cycle, entry, member, roster);
            return CycleRules.CanViewEntry(roles, cycle.State, entry.ReviewVersionId) &&
                (!entryId.HasValue || entry.Id == entryId) &&
                (!remarkId.HasValue || entry.Remarks.Any(r => r.Id == remarkId));
        }).ToArray();
        if (visible.Length == 0 && (member.Role != CourseRole.Teacher || entryId.HasValue || remarkId.HasValue))
            throw DomainException.NotFound();

        var items = await ReadAsync(cycle, member, visible, entryId, remarkId, ct);
        await snapshot.CommitAsync(ct);
        return new CycleHistory(cycle.ToRef(), items);
    }

    private async Task<HistoryItem[]> ReadAsync(ReviewCycle cycle, CourseMembership member, ReviewEntry[] entries,
        Guid? entryId, Guid? remarkId, CancellationToken ct)
    {
        var byEntry = entries.ToDictionary(e => e.Id);
        var remarks = entries.SelectMany(e => e.NumberedRemarks())
            .Where(item => !remarkId.HasValue || item.Remark.Id == remarkId)
            .ToDictionary(item => item.Remark.Id);
        var events = await unitOfWork.AuditLog.ListForCycleAsync(cycle.CourseId, cycle.Id,
            remarkId.HasValue ? [] : byEntry.Keys.ToArray(), remarks.Keys.ToArray(), ct);
        var users = await unitOfWork.Users.ListInfoAsync(HistoryMapping.UserIds(events), ct);
        var exceptions = entries.SelectMany(e => e.Exceptions).ToDictionary(e => e.Id);
        var mapping = new HistoryMapping(member, byEntry, remarks, exceptions, users);
        return events.Select(mapping.Describe).OfType<HistoryItem>()
            .Where(item => (!entryId.HasValue || item.EntryId == entryId) && (!remarkId.HasValue || item.RemarkId == remarkId))
            .OrderBy(item => item.CreatedAt).ThenBy(item => item.Id).ToArray();
    }
}
