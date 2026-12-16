using System.Net;
using System.Net.Http.Json;
using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.DTO.Remarks;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class ReworkVersionTests
{
    [Fact]
    public async Task RevisionsKeepTheOriginalReviewRemarkAndCompletionPinnedToV1()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var accepted = await api.AcceptOrbitAsync(await api.PublishOrbitAsync(cycle));
        var rework = await api.OpenReworkAsync(cycle, accepted.Entry);
        var coordinator = api.SignIn("mila");
        var path = Submission.Card(accepted.Entry.Id);
        var initial = await (await coordinator.GetAsync(path)).ReadAsync<Entry>();
        var first = Assert.Single(initial.Versions);
        Assert.True(first.IsReviewVersion);
        Assert.Contains(AllowedAction.UploadFile, initial.Summary.AllowedActions);
        Assert.DoesNotContain(AllowedAction.SubmitVersion, initial.Summary.AllowedActions);
        var bytes = Submission.Pdf.Concat("\n% revised\n"u8.ToArray()).ToArray();
        var upload = await coordinator.UploadAsync(accepted.Entry.Id, bytes);
        var key = Guid.NewGuid();
        var pending = await coordinator.SubmitAsync(initial.Summary, upload.Id, key);
        Assert.Contains("FILE_NOT_READY", await pending.Content.ReadAsStringAsync());
        Assert.Equal(ArtifactState.Ready, (await coordinator.CheckAsync(upload.Id)).State);
        var overview = await (await coordinator.GetAsync(Workflow.Cycle(rework.Id))).ReadAsync<Cycle>();
        Assert.Contains(AllowedAction.SubmitVersion, Assert.Single(overview.Entries).AllowedActions);
        var updated = await (await coordinator.SubmitAsync(initial.Summary, upload.Id, key))
            .ReadAsync<Entry>(HttpStatusCode.Created);
        Assert.Equal([2, 1], updated.Versions.Select(v => v.Number));
        Assert.Equal(first, updated.Versions[1]);
        Assert.False(updated.Versions[0].IsReviewVersion);
        Assert.Equal(first.Id, updated.Summary.ReviewVersionId);
        Assert.Equal(2, updated.Summary.LatestVersionNumber);
        Assert.DoesNotContain(AllowedAction.SubmitVersion, updated.Summary.AllowedActions);
        var reused = await coordinator.SubmitAsync(updated.Summary, upload.Id, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);

        var third = await coordinator.HandInAsync(updated.Summary);
        Assert.Equal([3, 2, 1], third.Versions.Select(v => v.Number));
        var retry = await (await coordinator.SubmitAsync(initial.Summary, upload.Id, key))
            .ReadAsync<Entry>(HttpStatusCode.Created);
        Assert.Equal(third.Versions, retry.Versions);
        var reviewer = api.SignIn("vera");
        Assert.Equal(bytes, await reviewer.GetByteArrayAsync(Submission.FileUrl(updated.Versions[0].Id)));
        Assert.Equal(Submission.Pdf, await reviewer.GetByteArrayAsync(Submission.FileUrl(first.Id)));
        var review = await (await reviewer.GetAsync($"{path}/review")).ReadAsync<Application.DTO.Entries.Review>();
        Assert.Equal(first, review.ReviewVersion);
        var remark = await (await reviewer.GetAsync(Remarks.Card(accepted.Remark.Id))).ReadAsync<RemarkCard>();
        Assert.Equal(first.Id, remark.ReviewVersionId);
        Assert.Equal(3, remark.Entry.LatestVersionNumber);
        await using var db = database.Open();
        var completion = await db.ReviewCompletions.SingleAsync(c => c.ReviewEntryId == accepted.Entry.Id);
        Assert.Equal(first.Id, completion.WorkVersionId);
        Assert.Equal(first.Id, (await db.Remarks.SingleAsync()).WorkVersionId);
        Assert.Equal(3, await db.AuditLog.CountAsync(a => a.EntityId == accepted.Entry.Id && a.Action == "submitVersion"));
    }

    [Fact]
    public async Task OnlyCoordinatorCanSubmitDuringReworkAndConcurrentRetriesCreateOneRevision()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var original = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var blocked = await api.SignIn("mila").SubmitAsync(original, Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        var rework = await api.OpenReworkAsync(cycle, original);
        var entry = rework.Entries.Single(e => e.Id == original.Id);
        var client = api.SignIn("mila");
        var upload = await client.UploadAsync(entry.Id);
        await client.CheckAsync(upload.Id);
        var key = Guid.NewGuid();
        foreach (var name in new[] { "teacher", "ivan", "oleg", "vera" })
            Assert.Equal(HttpStatusCode.Forbidden, (await api.SignIn(name).SubmitAsync(entry, upload.Id, key)).StatusCode);
        api.SignIn("mila");
        var results = await Task.WhenAll(client.SubmitAsync(entry, upload.Id, key), client.SubmitAsync(entry, upload.Id, key));
        foreach (var response in results)
            Assert.Equal(2, (await response.ReadAsync<Entry>(HttpStatusCode.Created)).Versions.Length);
        var conflict = await client.SubmitAsync(entry, upload.Id, Guid.NewGuid());
        Assert.Contains("VERSION_CONFLICT", await conflict.Content.ReadAsStringAsync());
        var latest = await (await client.GetAsync(Submission.Card(entry.Id))).ReadAsync<Entry>();
        var next = await client.UploadAsync(entry.Id);
        await client.CheckAsync(next.Id);
        await using var db = database.Open();
        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.ReworkDueAt, DateTimeOffset.UtcNow));
        var expired = await client.SubmitAsync(latest.Summary, next.Id, Guid.NewGuid());
        Assert.Contains("DEADLINE_EXPIRED", await expired.Content.ReadAsStringAsync());
        var final = await (await client.GetAsync(Submission.Card(entry.Id))).ReadAsync<Entry>();
        Assert.DoesNotContain(AllowedAction.UploadFile, final.Summary.AllowedActions);
        Assert.DoesNotContain(AllowedAction.SubmitVersion, final.Summary.AllowedActions);
        Assert.Equal(2, await db.WorkVersions.CountAsync(v => v.ReviewEntryId == entry.Id));
    }

    [Fact]
    public async Task ClosingAndSubmittingSerializeWithoutWritingAfterClosure()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.OpenReviewAsync(database);
        var rework = await api.OpenReworkAsync(cycle, cycle.Entries.Single(e => e.Team.Name == "Орбита"));
        var entry = rework.Entries.Single(e => e.Team.Name == "Орбита");
        using var teacher = new HttpClient { BaseAddress = api.Client.BaseAddress };
        teacher.DefaultRequestHeaders.Authorization = api.Client.DefaultRequestHeaders.Authorization;
        var coordinator = api.SignIn("mila");
        var upload = await coordinator.UploadAsync(entry.Id);
        await coordinator.CheckAsync(upload.Id);
        var key = Guid.NewGuid();
        var close = teacher.PostAsJsonAsync($"{Workflow.Cycle(cycle.Id)}/close", new CloseInput(rework.Version));
        var submit = coordinator.SubmitAsync(entry, upload.Id, key);
        await Task.WhenAll(close, submit);
        var closed = await (await close).ReadAsync<Cycle>();
        var accepted = (await submit).StatusCode == HttpStatusCode.Created;
        if (!accepted)
            Assert.Equal(HttpStatusCode.Conflict, (await submit).StatusCode);
        var final = closed.Entries.Single(e => e.Id == entry.Id);
        Assert.Equal(accepted ? 2 : 1, final.LatestVersionNumber);
        var refused = await coordinator.SubmitAsync(final, upload.Id, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        await using var db = database.Open();
        Assert.Equal(final.LatestVersionNumber, await db.WorkVersions.CountAsync(v => v.ReviewEntryId == entry.Id));
    }
}
