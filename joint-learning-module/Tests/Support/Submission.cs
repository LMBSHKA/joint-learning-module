using System.Net;
using System.Net.Http.Headers;
using Application.DTO.Artifacts;

namespace Tests.Support;

internal static class Submission
{
    // One blank page with a cross-reference table.
    internal static readonly byte[] Pdf = Convert.FromBase64String(
        "JVBERi0xLjQKMSAwIG9iago8PCAvVHlwZSAvQ2F0YWxvZyAvUGFnZXMgMiAwIFIgPj4KZW5kb2JqCjIgMCBvYmoKPDwgL1R5" +
        "cGUgL1BhZ2VzIC9LaWRzIFszIDAgUl0gL0NvdW50IDEgPj4KZW5kb2JqCjMgMCBvYmoKPDwgL1R5cGUgL1BhZ2UgL1BhcmVu" +
        "dCAyIDAgUiAvTWVkaWFCb3ggWzAgMCAyMDAgMjAwXSAvUmVzb3VyY2VzIDw8ID4+IC9Db250ZW50cyA0IDAgUiA+PgplbmRv" +
        "YmoKNCAwIG9iago8PCAvTGVuZ3RoIDQgPj4Kc3RyZWFtCnEgUQplbmRzdHJlYW0KZW5kb2JqCnhyZWYKMCA1CjAwMDAwMDAw" +
        "MDAgNjU1MzUgZiAKMDAwMDAwMDAwOSAwMDAwMCBuIAowMDAwMDAwMDU4IDAwMDAwIG4gCjAwMDAwMDAxMTUgMDAwMDAgbiAK" +
        "MDAwMDAwMDIxOSAwMDAwMCBuIAp0cmFpbGVyCjw8IC9TaXplIDUgL1Jvb3QgMSAwIFIgPj4Kc3RhcnR4cmVmCjI3MQolJUVP" +
        "Rgo=");

    internal static string Status(Guid id) => $"/api/v1/artifacts/{id}";

    internal static async Task<ArtifactInfo> UploadAsync(this HttpClient client, Guid entryId, byte[]? content = null)
    {
        using var form = new MultipartFormDataContent();
        var body = new ByteArrayContent(content ?? Pdf);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(body, "file", "report.pdf");
        return await (await client.PostAsync($"/api/v1/entries/{entryId}/artifacts", form))
            .ReadAsync<ArtifactInfo>(HttpStatusCode.Accepted);
    }

    internal static async Task<ArtifactInfo> CheckAsync(this HttpClient client, Guid id) =>
        await (await client.GetAsync(Status(id))).ReadAsync<ArtifactInfo>();
}
