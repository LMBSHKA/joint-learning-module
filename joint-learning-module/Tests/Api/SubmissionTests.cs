using System.Net;
using System.Text.Json;
using Application.DTO.Entries;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Tests.Support;

namespace Tests.Api;

public class SubmissionTests
{
    [Fact]
    public async Task ConcurrentDuplicateAndLostResponseProduceOneVersionAndOneEvent()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var entry = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var client = api.SignIn("mila");
        var upload = await client.UploadAsync(entry.Id);
        await client.CheckAsync(upload.Id);
        var key = Guid.NewGuid();
        var results = await Task.WhenAll(client.SubmitAsync(entry, upload.Id, key),
            client.SubmitAsync(entry, upload.Id, key));
        var first = await results[0].ReadAsync<Entry>(HttpStatusCode.Created);
        var second = await results[1].ReadAsync<Entry>(HttpStatusCode.Created);
        Assert.Equal(2, first.Summary.Version);
        Assert.Equal(1, first.Summary.LatestVersionNumber);
        var version = Assert.Single(first.Versions);
        Assert.False(version.IsReviewVersion);
        Assert.Equal(entry.Coordinator, version.Author);
        Assert.Equal(version, Assert.Single(second.Versions));
        var retry = await (await client.SubmitAsync(entry, upload.Id, key)).ReadAsync<JsonElement>(HttpStatusCode.Created);
        Assert.Equal(2, retry.GetProperty("entry").GetProperty("version").GetInt32());
        Assert.DoesNotContain("objectKey", retry.ToString());
        Assert.DoesNotContain(key.ToString(), retry.ToString());
        await Conflict(await client.SubmitAsync(entry, Guid.NewGuid(), key), "IDEMPOTENCY_CONFLICT");
        await Conflict(await client.SubmitAsync(entry, upload.Id, Guid.NewGuid()), "VERSION_CONFLICT");
        await Conflict(await client.SubmitAsync(first.Summary, upload.Id, Guid.NewGuid()), "TRANSITION_BLOCKED");
        await using var db = database.Open();
        Assert.Equal(1, await db.WorkVersions.CountAsync());
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "submitVersion"));
    }

    [Fact]
    public async Task SubmissionRequiresTheActiveCoordinatorReadyFileMatchingEntryAndDeadline()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var entry = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var other = cycle.Entries.Single(e => e.Team.Name == "Вектор");
        var foreign = await api.SignIn("ivan").UploadAsync(other.Id);
        await api.Client.CheckAsync(foreign.Id);
        var client = api.SignIn("mila");
        var bad = await client.UploadAsync(entry.Id, "%PDF-1.7"u8.ToArray());
        var upload = await client.UploadAsync(entry.Id);
        var key = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SubmitAsync(entry, upload.Id, null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SubmitAsync(entry, upload.Id, Guid.Empty)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.SubmitAsync(entry, foreign.Id, key)).StatusCode);
        var card = Submission.Card(entry.Id);
        var pending = await (await client.GetAsync(card)).ReadAsync<Entry>();
        Assert.DoesNotContain(AllowedAction.SubmitVersion, pending.Summary.AllowedActions);
        await Conflict(await client.SubmitAsync(entry, upload.Id, key), "FILE_NOT_READY");
        await client.CheckAsync(bad.Id);
        await Conflict(await client.SubmitAsync(entry, bad.Id, key), "FILE_QUARANTINED");
        await client.CheckAsync(upload.Id);
        var ready = await (await client.GetAsync(card)).ReadAsync<Entry>();
        Assert.Contains(AllowedAction.SubmitVersion, ready.Summary.AllowedActions);
        foreach (var name in new[] { "teacher", "oleg", "vera", "ivan" })
            Assert.Equal(HttpStatusCode.Forbidden, (await api.SignIn(name).SubmitAsync(entry, upload.Id, key)).StatusCode);

        await using var db = database.Open();
        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.SubmissionDueAt, DateTimeOffset.UtcNow));
        await Conflict(await api.SignIn("mila").SubmitAsync(entry, upload.Id, key), "DEADLINE_EXPIRED");
        Assert.False(await db.WorkVersions.AnyAsync());
        Assert.Equal(1, (await db.ReviewEntries.SingleAsync(e => e.Id == entry.Id)).Version);
    }

    private static async Task Conflict(HttpResponseMessage response, string code)
    {
        var error = await response.ReadAsync<JsonElement>(HttpStatusCode.Conflict);
        Assert.Equal(code, error.GetProperty("code").GetString());
    }

    [Fact]
    public async Task ConcurrentDistinctKeysCannotProduceTwoOriginalVersions()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var entry = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var client = api.SignIn("mila");
        var upload = await client.UploadAsync(entry.Id);
        await client.CheckAsync(upload.Id);
        var results = await Task.WhenAll(client.SubmitAsync(entry, upload.Id, Guid.NewGuid()),
            client.SubmitAsync(entry, upload.Id, Guid.NewGuid()));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);

        await using var db = database.Open();
        Assert.Equal(1, (await db.WorkVersions.SingleAsync()).Number);
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "submitVersion"));
    }
}
