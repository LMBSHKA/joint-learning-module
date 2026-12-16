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
    [EndpointDescription("Исполнитель на этапе rework до task.dueAt и reworkDueAt. Из карточки принятого замечания передайте version в expectedVersion, availableVersions[].id в workVersionId и место изменения в location. Версия должна быть новее исходной. После возврата можно повторно выбрать ту же v2 и уточнить место. Каждой новой попытке нужен новый UUID в Idempotency-Key. Повтор с тем же ключом и телом возвращает исходную отправку.")]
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

    [HttpPost("{attemptId}/return", Name = "returnAttempt")]
    [EndpointSummary("Вернуть исправление исполнителю")]
    [EndpointDescription("Действующий независимый рецензент на этапе rework до reworkDueAt. Возьмите remark.id, attempts[].id со статусом pending и version для expectedVersion из карточки. Обязательно укажите причину в reason. Замечание вернётся в accepted, исполнителю останется прежняя задача. Решение сохраняется в истории попыток и повторно не меняется.")]
    public Task<RemarkCard> Return(Guid remarkId, Guid attemptId, ReturnAttemptInput input, CancellationToken ct) =>
        corrections.ReturnAsync(remarkId, attemptId, input, ct);
}
