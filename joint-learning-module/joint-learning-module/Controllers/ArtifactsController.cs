using Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Models;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1/entries/{entryId}/artifacts"), Tags("Работа, версии и PDF")]
public sealed class ArtifactsController(IArtifactService artifacts) : ControllerBase
{
    [HttpPost(Name = "uploadArtifact")]
    [EndpointSummary("Загрузить PDF для проверки")]
    [EndpointDescription("Координатор в период сдачи. Возьмите ID из entries[].id в обзоре цикла. Одно поле file с application/pdf от 1 байта до 20 МиБ. Ответ checking не подтверждает сдачу.")]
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
}

[AttributeUsage(AttributeTargets.Method)]
internal sealed class PdfRequestLimitAttribute : Attribute, IAsyncResourceFilter
{
    // Reject oversized envelopes before form binding. The file itself has an independent limit.
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        if (context.HttpContext.Request.ContentLength > Artifact.MaxSize + 128 * 1024)
            throw DomainException.FileTooLarge();
        await next();
    }
}
