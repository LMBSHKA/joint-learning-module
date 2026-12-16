using Application.DTO.Entries;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Models.Exceptions;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1/entries"), Tags("Работа, версии и PDF")]
public sealed class EntriesController(IEntryService entries) : ControllerBase
{
    [HttpPost("{entryId}/versions", Name = "submitVersion")]
    [EndpointSummary("Подтвердить сдачу исходной версии")]
    [EndpointDescription("Координатор до срока сдачи. Передайте id и version работы из entries[], id проверенного PDF и новый UUID в Idempotency-Key. При потере ответа повторите с тем же ключом и телом.")]
    [ProducesResponseType<Entry>(201)]
    public async Task<ActionResult<Entry>> Submit(Guid entryId, SubmitVersionInput input,
        [FromHeader(Name = "Idempotency-Key"), BindRequired] Guid key, CancellationToken ct)
    {
        if (key == Guid.Empty || Request.Headers["Idempotency-Key"].Count != 1)
            throw DomainException.Invalid(new() { ["Idempotency-Key"] = ["Передайте один UUID операции."] });
        return StatusCode(201, await entries.SubmitAsync(entryId, input, key, ct));
    }
}
