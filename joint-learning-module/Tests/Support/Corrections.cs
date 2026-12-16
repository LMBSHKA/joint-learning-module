using System.Net;
using System.Net.Http.Json;
using Application.DTO.Remarks;

namespace Tests.Support;

internal static class Corrections
{
    internal static async Task<RemarkCard> PrepareAttemptAsync(this ApiHost api, TestDatabase database)
    {
        var cycle = await api.OpenReviewAsync(database);
        var accepted = await api.AcceptOrbitAsync(await api.PublishOrbitAsync(cycle));
        var rework = await api.OpenReworkAsync(cycle, accepted.Entry);
        var orbit = rework.Entries.Single(e => e.Id == accepted.Entry.Id);
        await api.SignIn("mila").HandInAsync(orbit);
        return await (await api.SignIn("oleg").GetAsync(Remarks.Card(accepted.Remark.Id))).ReadAsync<RemarkCard>();
    }

    internal static SubmitAttemptInput Input(RemarkCard card) =>
        new(card.Version, card.AvailableVersions[0].Id, "Второй абзац на странице 2");

    internal static string Attempt(Guid remarkId, Guid attemptId) => $"{Remarks.Card(remarkId)}/attempts/{attemptId}";

    internal static async Task<SubmittedAttempt> SubmitCorrectionAsync(this ApiHost api, RemarkCard card)
    {
        var response = await api.SignIn("oleg").AttemptAsync(card.Remark.Id, Input(card), Guid.NewGuid());
        return await response.ReadAsync<SubmittedAttempt>(HttpStatusCode.Created);
    }

    internal static async Task<HttpResponseMessage> AttemptAsync(this HttpClient client, Guid remarkId,
        SubmitAttemptInput input, Guid? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Remarks.Card(remarkId)}/attempts")
        {
            Content = JsonContent.Create(input)
        };
        if (key.HasValue)
            request.Headers.Add("Idempotency-Key", key.ToString());
        return await client.SendAsync(request);
    }
}
