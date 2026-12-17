using Application.DTO.Cycles;
using Application.Enums;

namespace Application.Rules;

internal static class NotificationRules
{
    internal static bool IsRecipient(HistoryItem item, Guid userId,
        Dictionary<Guid, Role[]> rolesByEntry, Dictionary<Guid, Guid> assigneeByRemark)
    {
        if (item.Actor?.Id == userId)
            return false;
        if (item.EntryId is not Guid entryId)
            return item.Action is "start" or "openReview" or "openRework" or "extendDeadline" or
                "close" or "closeWithExceptions" or "cancel";

        var roles = rolesByEntry[entryId];
        var teacher = roles.Contains(Role.Teacher);
        var coordinator = roles.Contains(Role.Coordinator);
        var reviewer = roles.Contains(Role.Reviewer);
        // A member can be the assignee on one remark and a bystander on the next.
        var assignee = roles.Contains(Role.Member) && item.RemarkId is Guid id &&
            assigneeByRemark.TryGetValue(id, out var current) && current == userId;
        return item.Action switch
        {
            "submitVersion" or "addException" or "excludeRemark" or "withdrawRemark" => true,
            "completeReview" or "publishRemark" or "clarifyRemark" => teacher || roles.Contains(Role.Member),
            "replaceAssignment" => item.CurrentUser?.Id == userId &&
                (item.Role == AssignmentRole.Coordinator ? coordinator : reviewer),
            "acceptRemark" or "reassignTask" => item.CurrentUser?.Id == userId && assignee,
            "disputeRemark" => teacher || reviewer,
            "resolveDispute" => coordinator || reviewer || assignee && item.CurrentUser?.Id == userId,
            "submitAttempt" => teacher || reviewer || coordinator,
            "returnAttempt" or "confirmAttempt" => teacher || coordinator || assignee,
            _ => false
        };
    }
}
