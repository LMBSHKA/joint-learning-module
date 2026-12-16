using System.Net;
using System.Net.Http.Json;
using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.DTO.Remarks;

namespace Tests.Support;

internal static class Remarks
{
    internal static string Card(Guid id) => $"/api/v1/remarks/{id}";
    internal static string Complete(Guid entryId) => $"{Submission.Card(entryId)}/review/complete";

    internal static PublishRemarkInput Input(Cycle cycle, EntrySummary entry) =>
        new(entry.Version, cycle.Criteria[0].Id, "Не раскрыта тема", "Нет пояснения в выводах");

    internal static async Task<HttpResponseMessage> PublishAsync(this HttpClient client, Guid entryId,
        PublishRemarkInput input, Guid? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Submission.Card(entryId)}/remarks")
        {
            Content = JsonContent.Create(input)
        };
        if (key.HasValue)
            request.Headers.Add("Idempotency-Key", key.ToString());
        return await client.SendAsync(request);
    }

    internal static async Task<RemarkCard> PublishOrbitAsync(this ApiHost api, Cycle cycle)
    {
        var entry = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var response = await api.SignIn("vera").PublishAsync(entry.Id, Input(cycle, entry), Guid.NewGuid());
        return await response.ReadAsync<RemarkCard>(HttpStatusCode.Created);
    }

    internal static async Task<RemarkCard> DisputeOrbitAsync(this ApiHost api, RemarkCard card)
    {
        var client = api.SignIn("mila");
        var input = new DisputeInput(card.Version, "Данные приведены в приложении");
        return await (await client.PostAsJsonAsync($"{Card(card.Remark.Id)}/dispute", input)).ReadAsync<RemarkCard>();
    }

    internal static async Task<RemarkCard> AcceptOrbitAsync(this ApiHost api, RemarkCard card)
    {
        var client = api.SignIn("mila");
        var path = Card(card.Remark.Id);
        var options = await (await client.GetAsync($"{path}/assignees")).ReadAsync<AssigneeOptions>();
        var assignee = options.Assignees.Single(u => u.Id != card.Entry.Coordinator.Id);
        var input = new AcceptRemarkInput(options.Version, assignee.Id, options.ReworkDueAt);
        return await (await client.PostAsJsonAsync($"{path}/accept", input)).ReadAsync<RemarkCard>();
    }

    internal static async Task<Cycle> OpenReworkAsync(this ApiHost api, Cycle cycle, EntrySummary orbit)
    {
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        foreach (var (entry, name) in new[] { (orbit, "vera"), (vector, "oleg") })
        {
            var response = await api.SignIn(name).PostAsJsonAsync(Complete(entry.Id), new CompleteReviewInput(entry.Version));
            await response.ReadAsync<Application.DTO.Entries.Review>();
        }
        var command = $"{Workflow.Cycle(cycle.Id)}/open-rework";
        return await (await api.SignIn("teacher").PostAsJsonAsync(command, new OpenReworkInput(cycle.Version)))
            .ReadAsync<Cycle>();
    }
}
