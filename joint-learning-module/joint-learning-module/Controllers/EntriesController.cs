using Application.DTO.Entries;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Net.Http.Headers;
using Models.Entities;
using Models.Exceptions;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1/entries"), Tags("Работа, версии и PDF")]
public sealed class EntriesController(IEntryService entries) : ControllerBase
{
    [HttpPost("{entryId}/versions", Name = "submitVersion")]
    [EndpointSummary("Подтвердить сдачу версии работы")]
    [EndpointDescription("Координатор на этапе submission до submissionDueAt сдаёт v1, на этапе rework до reworkDueAt добавляет v2 и последующие версии. Возьмите id и version работы из entries[], передайте expectedVersion, artifactId новой загрузки ready и новый UUID в Idempotency-Key. При потере ответа повторите с тем же ключом и телом. Закреплённая версия не меняется.")]
    [ProducesResponseType<Entry>(201)]
    public async Task<ActionResult<Entry>> Submit(Guid entryId, SubmitVersionInput input,
        [FromHeader(Name = "Idempotency-Key"), BindRequired] Guid key, CancellationToken ct)
    {
        if (key == Guid.Empty || Request.Headers["Idempotency-Key"].Count != 1)
            throw DomainException.Invalid(new() { ["Idempotency-Key"] = ["Передайте один UUID операции."] });
        return StatusCode(201, await entries.SubmitAsync(entryId, input, key, ct));
    }

    [HttpGet("{entryId}", Name = "getEntry")]
    [EndpointSummary("Открыть работу и историю версий")]
    [EndpointDescription("Преподаватель и команда авторов, рецензент после открытия проверки. Возьмите entries[].id из обзора цикла. Версии отсортированы от новой к старой. isReviewVersion указывает на исходную версию, закреплённую для рецензии.")]
    public Task<Entry> Get(Guid entryId, CancellationToken ct) => entries.GetAsync(entryId, ct);

    [HttpGet("~/api/v1/versions/{versionId}/file", Name = "getVersionFile")]
    [EndpointSummary("Открыть PDF сданной версии")]
    [EndpointDescription("Укажите versions[].id из карточки работы. Доступ преподавателю и команде, рецензенту после открытия проверки. Ответ содержит PDF для встроенного просмотра.")]
    [Produces(Artifact.PdfMediaType)]
    [ProducesResponseType(typeof(FileStreamResult), 200)]
    public async Task<IActionResult> FileContent(Guid versionId, CancellationToken ct)
    {
        var file = await entries.OpenFileAsync(versionId, ct);
        var disposition = new ContentDispositionHeaderValue("inline");
        disposition.SetHttpFileName(file.Filename);
        Response.GetTypedHeaders().ContentDisposition = disposition;
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file.Content, Artifact.PdfMediaType);
    }
}
