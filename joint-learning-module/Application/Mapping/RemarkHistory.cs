using System.Text.Json;
using Application.DTO.Courses;
using Application.DTO.Remarks;
using Application.Records;
using Models.Entities;

namespace Application.Mapping;

internal sealed record RemarkHistory(Clarification[] Clarifications, DisputeInfo? Dispute, ResolutionInfo? Resolution)
{
    internal static RemarkHistory From(AuditEntry[] events, UserInfo author, int version)
    {
        var clarifications = new List<Clarification>();
        DisputeInfo? dispute = null;
        ResolutionInfo? resolution = null;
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
            }
        }
        return new RemarkHistory(clarifications.ToArray(), dispute, resolution);
    }
}
