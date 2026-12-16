using Application.DTO.Remarks;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Models.Exceptions;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1/remarks/{remarkId}"), Tags("Замечания")]
public sealed class RemarksController(IRemarkService remarks) : ControllerBase
{
    [HttpPost("~/api/v1/entries/{entryId}/remarks", Name = "publishRemark")]
    [EndpointSummary("Опубликовать замечание")]
    [EndpointDescription("Назначенный рецензент до срока и завершения проверки на этапе review. В рецензии возьмите entry.id, entry.version для expectedVersion и criteria[].id для criterionId. Укажите проблему и обоснование. Для нового замечания передайте новый UUID в Idempotency-Key. При потере ответа повторите с тем же ключом и телом.")]
    [ProducesResponseType<RemarkCard>(201)]
    public async Task<ActionResult<RemarkCard>> Publish(Guid entryId, PublishRemarkInput input,
        [FromHeader(Name = "Idempotency-Key"), BindRequired] Guid key, CancellationToken ct)
    {
        if (key == Guid.Empty || Request.Headers["Idempotency-Key"].Count != 1)
            throw DomainException.Invalid(new() { ["Idempotency-Key"] = ["Передайте один UUID операции."] });
        return StatusCode(201, await remarks.PublishAsync(entryId, input, key, ct));
    }

    [HttpGet(Name = "getRemark")]
    [EndpointSummary("Открыть замечание")]
    [EndpointDescription("Преподаватель, участник команды авторов или назначенный рецензент с момента публикации. Возьмите remarks[].id из карточки работы или рецензии. reviewVersionId указывает на проверявшуюся версию.")]
    public Task<RemarkCard> Get(Guid remarkId, CancellationToken ct) => remarks.GetAsync(remarkId, ct);
}
