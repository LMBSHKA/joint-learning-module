using Application.DTO.Cycles;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Mapping;
using Application.Records;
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
    public async Task<CycleHistory> HistoryAsync(Guid cycleId, Guid? entryId, Guid? remarkId, CancellationToken ct) =>
        (await LoadAsync(cycleId, entryId, remarkId, ct)).History;

    public async Task<CycleNotifications> NotificationsAsync(Guid cycleId, CancellationToken ct)
    {
        var (history, member, visible) = await LoadAsync(cycleId, null, null, ct);
        var roles = visible.ToDictionary(item => item.Entry.Id, item => item.Roles);
        var tasks = visible.SelectMany(item => item.Entry.Remarks).Where(r => r.Task != null)
            .ToDictionary(r => r.Id, r => r.Task!.AssigneeId);
        var items = Enumerable.Reverse(history.Items)
            .Where(item => NotificationRules.IsRecipient(item, member.UserId, roles, tasks))
            .Select(item => item.ToNotification(member.UserId)).ToArray();
        return new CycleNotifications(history.Cycle, items);
    }

    private async Task<(CycleHistory History, CourseMembership Member, VisibleEntry[] Entries)> LoadAsync(
        Guid cycleId, Guid? entryId, Guid? remarkId, CancellationToken ct)
    {
        // A replacement may commit between checking assignments and reading the audit log.
        await using var snapshot = await unitOfWork.BeginReadSnapshotAsync(ct);
        var cycle = await unitOfWork.ReviewCycles.FindWithDetailsAsync(cycleId, ct)
            ?? throw DomainException.NotFound();
        var member = await access.RequireAsync(cycle.CourseId, ct);
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var entries = await unitOfWork.ReviewEntries.ListForCycleAsync(cycleId, ct);
        var visible = entries.Select(entry => new VisibleEntry(entry, roster, CycleRules.Roles(cycle, entry, member, roster)))
            .Where(item => CycleRules.CanViewEntry(item.Roles, cycle.State, item.Entry.ReviewVersionId) &&
                (!entryId.HasValue || item.Entry.Id == entryId) &&
                (!remarkId.HasValue || item.Entry.Remarks.Any(r => r.Id == remarkId)))
            .ToArray();
        if (visible.Length == 0 && (member.Role != CourseRole.Teacher || entryId.HasValue || remarkId.HasValue))
            throw DomainException.NotFound();

        var items = await ReadAsync(cycle, visible, member, entryId, remarkId, ct);
        await snapshot.CommitAsync(ct);
        return (new CycleHistory(cycle.ToRef(), items), member, visible);
    }

    private async Task<HistoryItem[]> ReadAsync(ReviewCycle cycle, VisibleEntry[] visible, CourseMembership member,
        Guid? entryId, Guid? remarkId, CancellationToken ct)
    {
        var byEntry = visible.ToDictionary(item => item.Entry.Id, item => item.Entry);
        var entries = byEntry.Values;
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
