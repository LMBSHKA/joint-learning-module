using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Application.DTO.Cycles;
using Application.Enums;
using Data.Storage;
using Microsoft.EntityFrameworkCore;
using Models.Entities;
using Tests.Support;

namespace Tests.Api;

public class ArtifactTests
{
    private static readonly byte[] Pdf = "%PDF-1.7\n%%EOF"u8.ToArray();

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, Guid entryId,
        byte[] bytes, string name = "report.pdf", string mediaType = "application/pdf")
    {
        using var form = new MultipartFormDataContent();
        var body = new ByteArrayContent(bytes);
        body.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        form.Add(body, "file", name);
        return await client.PostAsync($"/api/v1/entries/{entryId}/artifacts", form);
    }

    [Fact]
    public async Task CoordinatorCanOnlyUploadIntoOwnEntryUntilDeadline()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        var cycle = await client.StartAsync(database);
        var orbit = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        var vector = cycle.Entries.Single(e => e.Team.Name == "Вектор");

        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(client, orbit.Id, Pdf)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(api.SignIn("oleg"), orbit.Id, Pdf)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(api.SignIn("mila"), vector.Id, Pdf)).StatusCode);

        var url = Workflow.Cycle(cycle.Id);
        var card = await (await client.GetAsync(url)).ReadAsync<Cycle>();
        Assert.Contains(AllowedAction.UploadFile, Assert.Single(card.Entries).AllowedActions);
        var response = await (await UploadAsync(client, orbit.Id, Pdf, "../report.pdf"))
            .ReadAsync<JsonElement>(HttpStatusCode.Accepted);
        Assert.Equal("checking", response.GetProperty("state").GetString());
        Assert.Equal("report.pdf", response.GetProperty("filename").GetString());
        Assert.False(response.TryGetProperty("objectKey", out _));

        await using var db = database.Open();
        var artifact = await db.Artifacts.SingleAsync();
        Assert.Equal(orbit.Coordinator.Id, artifact.OwnerId);
        Assert.Equal(orbit.Id, artifact.ReviewEntryId);
        Assert.Equal(cycle.Course.Id, artifact.CourseId);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Pdf)), artifact.Sha256);
        Assert.Equal(Pdf, await File.ReadAllBytesAsync(Path.Combine(api.PdfDirectory, artifact.ObjectKey)));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/App_Data/artifacts/{artifact.ObjectKey}")).StatusCode);
        Assert.Equal(1, await db.AuditLog.CountAsync(a => a.Action == "uploadFile"));

        await db.ReviewCycles.ExecuteUpdateAsync(s => s.SetProperty(c => c.SubmissionDueAt, DateTimeOffset.UtcNow));
        var expired = await UploadAsync(client, orbit.Id, Pdf);
        Assert.Equal(HttpStatusCode.Conflict, expired.StatusCode);
        Assert.Contains("DEADLINE_EXPIRED", await expired.Content.ReadAsStringAsync());
        var latest = await (await client.GetAsync(url)).ReadAsync<Cycle>();
        Assert.Equal([AllowedAction.ViewEntry], Assert.Single(latest.Entries).AllowedActions);
        Assert.Single(Directory.GetFiles(api.PdfDirectory));
    }

    [Fact]
    public async Task UploadEnforcesTypeSignatureAndInclusiveSizeLimit()
    {
        await using var database = await TestDatabase.CreateAsync();
        await using var api = await ApiHost.StartAsync(database: database);
        var client = api.SignIn("teacher");
        var cycle = await client.StartAsync(database);
        var entry = cycle.Entries.Single(e => e.Team.Name == "Орбита");
        api.SignIn("mila");
        Assert.Equal(HttpStatusCode.BadRequest, (await UploadAsync(client, entry.Id, [])).StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await UploadAsync(client, entry.Id, "wrong"u8.ToArray())).StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await UploadAsync(client, entry.Id, Pdf, "a.txt")).StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType,
            (await UploadAsync(client, entry.Id, Pdf, mediaType: "text/plain")).StatusCode);
        var longName = await (await UploadAsync(client, entry.Id, Pdf, new string('x', 197) + ".pdf"))
            .ReadAsync<JsonElement>(HttpStatusCode.BadRequest);
        Assert.True(longName.GetProperty("errors").TryGetProperty("file", out _));
        var oversized = await UploadAsync(client, entry.Id, new byte[Artifact.MaxSize + 1]);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, oversized.StatusCode);
        Assert.Contains("FILE_TOO_LARGE", await oversized.Content.ReadAsStringAsync());
        var overRequestLimit = await UploadAsync(client, entry.Id, new byte[Artifact.MaxSize + 256 * 1024]);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, overRequestLimit.StatusCode);
        Assert.Contains("FILE_TOO_LARGE", await overRequestLimit.Content.ReadAsStringAsync());
        Assert.Empty(Directory.GetFiles(api.PdfDirectory));

        var exact = new byte[Artifact.MaxSize];
        Pdf.CopyTo(exact, 0);
        Assert.Equal(HttpStatusCode.Accepted, (await UploadAsync(client, entry.Id, exact, new string('x', 196) + ".pdf")).StatusCode);
        await using var db = database.Open();
        Assert.Equal(Artifact.MaxSize, (await db.Artifacts.SingleAsync()).SizeBytes);
    }

    [Fact]
    public async Task InterruptedCopyLeavesNoFileAndAllowsRetry()
    {
        await using var api = await ApiHost.StartAsync();
        var store = new PdfStore(api.PdfDirectory);
        await using var interrupted = new InterruptedStream();
        await Assert.ThrowsAsync<IOException>(() => store.SaveAsync(interrupted, default));
        Assert.Empty(Directory.GetFiles(api.PdfDirectory));
        await store.SaveAsync(new MemoryStream(Pdf), default);
        Assert.Single(Directory.GetFiles(api.PdfDirectory));
    }

    private sealed class InterruptedStream() : MemoryStream(Pdf)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Position == Length ? throw new IOException("Соединение прервано.") : base.ReadAsync(buffer, cancellationToken);
    }

    [Fact]
    public async Task ContractOnlyExposesImplementedOperations()
    {
        await using var api = await ApiHost.StartAsync();
        var doc = await api.Client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        var paths = doc.GetProperty("paths");
        var operations = paths.EnumerateObject().SelectMany(p => p.Value.EnumerateObject()).Select(p => p.Value).ToList();
        Assert.Equal(39, operations.Count);
        Assert.Equal(operations.Count, operations.Select(o => o.GetProperty("operationId").GetString()).Distinct().Count());
        Assert.All(operations, o =>
        {
            Assert.True(o.TryGetProperty("description", out _));
            Assert.True(o.TryGetProperty("summary", out _));
            Assert.True(o.GetProperty("responses").TryGetProperty("401", out _));
        });
        var upload = paths.GetProperty("/api/v1/entries/{entryId}/artifacts").GetProperty("post");
        var body = upload.GetProperty("requestBody").GetProperty("content").GetProperty("multipart/form-data");
        Assert.Contains("file", body.GetRawText());
        Assert.Contains("binary", body.GetRawText());
        foreach (var status in new[] { "202", "409", "413", "415" })
            Assert.True(upload.GetProperty("responses").TryGetProperty(status, out _));
    }
}
