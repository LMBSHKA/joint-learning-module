using System.Net;
using Application.DTO.Entries;
using Application.Enums;
using Microsoft.EntityFrameworkCore;
using Models.Enums;
using Tests.Support;

namespace Tests.Api;

public class VersionFileTests
{
    [Fact]
    public async Task AuthorsAndTeacherCanOpenTheExactFileButNotTheOtherTeamOrFutureReviewer()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var submitted = await api.SignIn("mila").HandInAsync(orbit);
        var version = Assert.Single(submitted.Versions);
        var card = Submission.Card(orbit.Id);
        var file = Submission.FileUrl(version.Id);

        foreach (var name in new[] { "teacher", "mila", "oleg" })
        {
            var client = api.SignIn(name);
            var entry = await (await client.GetAsync(card)).ReadAsync<Entry>();
            Assert.Equal(version, Assert.Single(entry.Versions));
            Assert.Contains(AllowedAction.ViewPdf, entry.Summary.AllowedActions);
            Assert.Equal(name == "teacher", entry.Summary.AssignmentReason != null);
            using var response = await client.GetAsync(file);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
            Assert.Equal("inline", response.Content.Headers.ContentDisposition?.DispositionType);
            Assert.Equal("report.pdf", response.Content.Headers.ContentDisposition?.FileNameStar);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.Equal(Submission.Pdf, await response.Content.ReadAsByteArrayAsync());
        }

        foreach (var name in new[] { "ivan", "vera" })
        {
            var client = api.SignIn(name);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(card)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(file)).StatusCode);
        }
        await using var db = database.Open();
        await db.TeamMemberships.Where(m => m.User.Subject == "demo:oleg")
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.LeftAt, DateTimeOffset.UtcNow));
        Assert.Equal(HttpStatusCode.NotFound, (await api.SignIn("oleg").GetAsync(file)).StatusCode);
    }

    [Fact]
    public async Task DownloadRechecksIntegrityStateAndDeletionWithoutExposingStorageKeys()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var cycle = await api.SignIn("teacher").StartAsync(database);
        var entry = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var client = api.SignIn("mila");
        var submitted = await client.HandInAsync(entry);
        var url = Submission.FileUrl(submitted.Versions[0].Id);
        await using var db = database.Open();
        var artifact = await db.Artifacts.SingleAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Submission.FileUrl(artifact.Id))).StatusCode);
        foreach (var state in new[] { ArtifactState.Checking, ArtifactState.Failed, ArtifactState.Quarantined })
        {
            artifact.State = state;
            await db.SaveChangesAsync();
            var denied = await client.GetAsync(url);
            Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
            Assert.DoesNotContain(artifact.ObjectKey, await denied.Content.ReadAsStringAsync());
        }
        artifact.State = ArtifactState.Ready;
        await db.SaveChangesAsync();
        await File.WriteAllBytesAsync(Path.Combine(api.PdfDirectory, artifact.ObjectKey), new byte[artifact.SizeBytes]);
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync(url)).StatusCode);
        artifact.DeletedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url)).StatusCode);
    }
}
