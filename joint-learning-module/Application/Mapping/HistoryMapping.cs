using System.Text.Json;
using Application.DTO.Courses;
using Application.DTO.Cycles;
using Application.DTO.Teams;
using Application.Enums;
using Application.Records;
using Models.Entities;
using Models.Enums;

namespace Application.Mapping;

internal sealed class HistoryMapping(
    CourseMembership member,
    Dictionary<Guid, ReviewEntry> entries,
    Dictionary<Guid, (Remark Remark, int Number)> remarks,
    Dictionary<Guid, ReviewException> exceptions,
    Dictionary<Guid, UserInfo> users)
{
    private sealed record Assignment(Guid? AssigneeId, DateTimeOffset? DueAt);
    private sealed record VersionLink(Guid? VersionId, Guid? WorkVersionId, Guid? AttemptId, bool? NoRemarks);
    private sealed record ExceptionLink(Guid ExceptionId);

    private static T Read<T>(AuditEntry item) => JsonSerializer.Deserialize<T>(item.Changes, JsonSerializerOptions.Web)!;

    internal static Guid[] UserIds(AuditEntry[] events)
    {
        var actors = events.Select(e => e.ActorId);
        var assignees = events.Where(e => e.Action is "acceptRemark" or "resolveDispute")
            .Select(e => Read<Assignment>(e).AssigneeId);
        return actors.Concat(assignees).OfType<Guid>().Distinct().ToArray();
    }

    // Only project known events. Audit payloads can refer to other teams and internal storage objects.
    internal HistoryItem? Describe(AuditEntry item)
    {
        var actor = item.ActorId is Guid actorId ? users.GetValueOrDefault(actorId) : null;
        var result = new HistoryItem(item.Id, item.CreatedAt, actor, item.Action, null, null, null, null,
            item.FromState, item.ToState, item.Reason);
        switch (item.EntityType)
        {
            case "cycle":
                return CycleEvent(item, result);
            case "entry":
                var entry = entries[item.EntityId];
                return EntryEvent(item, ForEntry(result, entry), entry);
            case "remark":
                var (remark, number) = remarks[item.EntityId];
                var work = entries[remark.ReviewEntryId];
                var scoped = ForEntry(result, work) with { RemarkId = remark.Id, RemarkNumber = number };
                return RemarkEvent(item, scoped, remark, work);
            default:
                return null;
        }
    }

    private static HistoryItem ForEntry(HistoryItem item, ReviewEntry entry) =>
        item with { EntryId = entry.Id, Team = new TeamInfo(entry.TeamId, entry.Team.Name) };

    private HistoryItem? CycleEvent(AuditEntry item, HistoryItem result)
    {
        var teacher = member.Role == CourseRole.Teacher;
        switch (item.Action)
        {
            case "createCycle" or "editSettings" or "editEntries":
                return teacher ? result : null;
            case "start" or "openReview" or "openRework" or "close" or "closeWithExceptions" or "cancel":
                return result;
            case "extendDeadline":
                var deadline = Read<DeadlineEvent>(item);
                return result with
                {
                    Stage = deadline.Stage, PreviousDueAt = deadline.PreviousDueAt, DueAt = deadline.DueAt,
                    Reason = teacher ? item.Reason : null
                };
            case "addException":
                // This cycle event belongs to a single work, just like its persisted exception.
                var link = Read<ExceptionLink>(item);
                if (!exceptions.TryGetValue(link.ExceptionId, out var exception))
                    return null;
                return ForEntry(result, entries[exception.ReviewEntryId]) with { ExceptionTarget = exception.TargetType };
            default:
                return null;
        }
    }

    private HistoryItem? EntryEvent(AuditEntry item, HistoryItem result, ReviewEntry entry)
    {
        switch (item.Action)
        {
            case "submitVersion" or "completeReview":
                return WithVersion(result, Read<VersionLink>(item), entry);
            case "replaceAssignment":
                var change = Read<ReplacementEvent>(item);
                var teacher = member.Role == CourseRole.Teacher;
                if (!teacher && change.Current.Id != member.UserId)
                    return null;
                return result with
                {
                    Role = change.Role, CurrentUser = change.Current,
                    PreviousUser = teacher ? change.Previous : null, Reason = teacher ? item.Reason : null
                };
            default:
                return null;
        }
    }

    private HistoryItem? RemarkEvent(AuditEntry item, HistoryItem result, Remark remark, ReviewEntry entry)
    {
        switch (item.Action)
        {
            case "publishRemark":
                return WithVersion(result with { Text = remark.Problem }, Read<VersionLink>(item), entry);
            case "clarifyRemark" when item.ActorId == remark.AuthorId:
                return result with { Text = Read<ClarificationEvent>(item).Text };
            case "disputeRemark" or "withdrawRemark":
                return result;
            case "acceptRemark" or "resolveDispute":
                var assignment = Read<Assignment>(item);
                return result with
                {
                    Decision = item.Action == "resolveDispute" ? Read<ResolutionEvent>(item).Decision : null,
                    CurrentUser = assignment.AssigneeId is Guid id ? users.GetValueOrDefault(id) : null,
                    DueAt = assignment.DueAt
                };
            case "reassignTask":
                var change = Read<ReassignmentEvent>(item);
                return result with
                {
                    PreviousUser = change.PreviousAssignee, CurrentUser = change.Assignee,
                    PreviousDueAt = change.PreviousDueAt, DueAt = change.DueAt
                };
            case "submitAttempt" or "confirmAttempt" or "returnAttempt":
                return WithVersion(result, Read<VersionLink>(item), entry);
            case "excludeRemark":
                return result with { ExceptionTarget = IssueTarget.Remark };
            default:
                return null;
        }
    }

    private static HistoryItem? WithVersion(HistoryItem result, VersionLink link, ReviewEntry entry)
    {
        var version = entry.Versions.SingleOrDefault(v => v.Id == (link.WorkVersionId ?? link.VersionId));
        if (version == null)
            return null;
        return result with
        {
            WorkVersionId = version.Id, VersionNumber = version.Number, AttemptId = link.AttemptId,
            NoRemarks = link.NoRemarks
        };
    }
}
