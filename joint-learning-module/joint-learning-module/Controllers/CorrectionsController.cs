using Application.DTO.Remarks;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1/remarks/{remarkId}/attempts"), Tags("Исправления")]
public sealed class CorrectionsController(ICorrectionService corrections) : ControllerBase
{
    [HttpPost(Name = "submitAttempt")]
    [EndpointSummary("Предъявить исправление")]
    [EndpointDescription("Исполнитель этой задачи на этапе rework до task.dueAt и reworkDueAt. Из карточки принятого замечания передайте version в expectedVersion, availableVersions[].id в workVersionId и место изменения в location. Требуется версия новее исходной. Передайте новый UUID в Idempotency-Key. При повторе с тем же ключом и телом возвращаются исходная попытка и версия замечания на момент отправки.")]
    [ProducesResponseType<SubmittedAttempt>(201)]
    public async Task<ActionResult<SubmittedAttempt>> Submit(Guid remarkId, SubmitAttemptInput input,
        [FromHeader(Name = "Idempotency-Key"), BindRequired] Guid key, CancellationToken ct)
    {
        IdempotencyKey.RequireSingle(Request, key);
        return StatusCode(201, await corrections.SubmitAsync(remarkId, input, key, ct));
    }

    [HttpPost("{attemptId}/confirm", Name = "confirmAttempt")]
    [EndpointSummary("Подтвердить исправление")]
    [EndpointDescription("Действующий независимый рецензент на этапе rework до reworkDueAt. Из карточки замечания возьмите remark.id, attempts[].id со статусом pending и version для expectedVersion. Решение относится к workVersionId выбранной попытки. Исполнитель не может подтвердить свою отправку.")]
    public Task<RemarkCard> Confirm(Guid remarkId, Guid attemptId, ConfirmAttemptInput input, CancellationToken ct) =>
        corrections.ConfirmAsync(remarkId, attemptId, input, ct);
}
