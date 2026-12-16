using System.Net;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class ArtifactCheckTests
{
    [Fact]
    public async Task OnlyTheActiveUploadingCoordinatorCanCheckAndRetry()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var entry = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var upload = await api.SignIn("mila").UploadAsync(entry.Id);
        Assert.Equal(ArtifactState.Checking, upload.State);
        foreach (var name in new[] { "teacher", "ivan", "oleg", "vera" })
            Assert.Equal(HttpStatusCode.NotFound, (await api.SignIn(name).GetAsync(Submission.Status(upload.Id))).StatusCode);

        await using var db = database.Open();
        var artifact = await db.Artifacts.AsNoTracking().SingleAsync();
        var file = Path.Combine(api.PdfDirectory, artifact.ObjectKey);
        File.Delete(file);
        var client = api.SignIn("mila");
        var failed = await client.CheckAsync(upload.Id);
        Assert.Equal(ArtifactState.Failed, failed.State);
        Assert.Equal("TEMPORARY_FAILURE", failed.ErrorCode);

        await File.WriteAllBytesAsync(file, Submission.Pdf);
        var ready = await client.CheckAsync(upload.Id);
        Assert.Equal(ArtifactState.Ready, ready.State);
        Assert.Null(ready.ErrorCode);
        Assert.Equal(ready, await client.CheckAsync(upload.Id));

        await db.TeamMemberships.Where(m => m.UserId == artifact.OwnerId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.LeftAt, DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Submission.Status(upload.Id))).StatusCode);
    }

    [Fact]
    public async Task UnreadableAndModifiedFilesStayInQuarantine()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var entry = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var client = api.SignIn("mila");
        var bad = await client.UploadAsync(entry.Id, "%PDF-1.7\n%%EOF"u8.ToArray());
        var changed = await client.UploadAsync(entry.Id);
        await using var db = database.Open();
        var artifact = await db.Artifacts.SingleAsync(a => a.Id == changed.Id);
        var bytes = Submission.Pdf.ToArray();
        bytes[7]++;
        await File.WriteAllBytesAsync(Path.Combine(api.PdfDirectory, artifact.ObjectKey), bytes);

        foreach (var upload in new[] { bad, changed })
        {
            var result = await client.CheckAsync(upload.Id);
            Assert.Equal(ArtifactState.Quarantined, result.State);
            Assert.Equal("FILE_QUARANTINED", result.ErrorCode);
            Assert.Equal(result, await client.CheckAsync(upload.Id));
        }
    }
}
