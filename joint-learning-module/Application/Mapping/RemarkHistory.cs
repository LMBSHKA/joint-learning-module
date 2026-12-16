using System.Text.Json;
using Application.DTO.Courses;
using Application.DTO.Remarks;
using Application.Records;
using Models.Entities;

namespace Application.Mapping;

internal sealed record RemarkHistory(Clarification[] Clarifications, DisputeInfo? Dispute, ResolutionInfo? Resolution,
    WithdrawalInfo? Withdrawal, TaskChange[] TaskChanges)
{
    internal static RemarkHistory From(AuditEntry[] events, UserInfo author, int version)
    {
        var clarifications = new List<Clarification>();
        var changes = new List<TaskChange>();
        DisputeInfo? dispute = null;
        ResolutionInfo? resolution = null;
        WithdrawalInfo? withdrawal = null;
        foreach (var item in events.OrderBy(a => a.CreatedAt).ThenBy(a => a.Id))
        {
            switch (item.Action)
            {
                case "clarifyRemark":
                    var text = JsonSerializer.Deserialize<ClarificationEvent>(item.Changes, JsonSerializerOptions.Web)!;
                    if (text.Version <= version)
                        clarifications.Add(new Clarification(item.Id, author, text.Text, item.CreatedAt));
                    break;
                case "disputeRemark":
                    var objection = JsonSerializer.Deserialize<DisputeEvent>(item.Changes, JsonSerializerOptions.Web)!;
                    if (objection.Version <= version)
                        dispute = new DisputeInfo(new UserInfo(item.ActorId!.Value, objection.AuthorName),
                            item.Reason!, item.CreatedAt);
                    break;
                case "resolveDispute":
                    var decision = JsonSerializer.Deserialize<ResolutionEvent>(item.Changes, JsonSerializerOptions.Web)!;
                    if (decision.Version <= version)
                        resolution = new ResolutionInfo(decision.Decision,
                            new UserInfo(item.ActorId!.Value, decision.TeacherName), item.Reason!, item.CreatedAt,
                            decision.AssigneeId, decision.DueAt);
                    break;
                case "withdrawRemark":
                    var withdrawn = JsonSerializer.Deserialize<WithdrawalEvent>(item.Changes, JsonSerializerOptions.Web)!;
                    if (withdrawn.Version <= version)
                        withdrawal = new WithdrawalInfo(new UserInfo(item.ActorId!.Value, withdrawn.TeacherName),
                            item.Reason!, item.CreatedAt);
                    break;
                case "reassignTask":
                    var change = JsonSerializer.Deserialize<ReassignmentEvent>(item.Changes, JsonSerializerOptions.Web)!;
                    if (change.Version <= version)
                        changes.Add(new TaskChange(change.Version, new UserInfo(item.ActorId!.Value, change.AuthorName),
                            item.Reason!, change.PreviousAssignee, change.Assignee, change.PreviousDueAt, change.DueAt,
                            item.CreatedAt));
                    break;
            }
        }
        return new RemarkHistory(clarifications.ToArray(), dispute, resolution, withdrawal,
            changes.OrderBy(c => c.Version).ToArray());
    }
}
