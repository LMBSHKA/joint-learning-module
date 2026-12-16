using Application.DTO.Artifacts;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Models.Exceptions;
using Review.Api.Filters;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1/entries/{entryId}/artifacts"), Tags("Работа, версии и PDF")]
public sealed class ArtifactsController(IArtifactService artifacts) : ControllerBase
{
    [HttpPost(Name = "uploadArtifact")]
    [EndpointSummary("Загрузить PDF для проверки")]
    [EndpointDescription("Координатор до срока сдачи или доработки. Возьмите ID из entries[].id в обзоре цикла. Одно поле file с application/pdf от 1 байта до 20 МиБ. Для каждой версии нужна отдельная загрузка. Ответ checking не подтверждает сдачу.")]
    [Consumes("multipart/form-data")]
    [PdfRequestLimit]
    [ProducesResponseType<ArtifactInfo>(202)]
    public async Task<ActionResult<ArtifactInfo>> Upload(Guid entryId, IFormFile file, CancellationToken ct)
    {
        if (Request.Form.Files.Count != 1)
            throw DomainException.Invalid(new() { ["file"] = ["Загрузите ровно один файл."] });

        await using var stream = file.OpenReadStream();
        return Accepted(await artifacts.UploadAsync(entryId, stream, file.FileName, file.ContentType, file.Length, ct));
    }

    [HttpGet("~/api/v1/artifacts/{artifactId}", Name = "getArtifact")]
    [EndpointSummary("Проверить загруженный PDF")]
    [EndpointDescription("Только загрузивший файл координатор. Передайте id из uploadArtifact. До закрытия цикла запрос запускает локальную проверку. При failed повторите запрос, при quarantined загрузите другой PDF. Сдать можно только ready. После закрытия доступно только чтение сохранённого статуса.")]
    public Task<ArtifactInfo> Get(Guid artifactId, CancellationToken ct) => artifacts.GetAsync(artifactId, ct);
}
