using Application.DTO.Remarks;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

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
        IdempotencyKey.RequireSingle(Request, key);
        return StatusCode(201, await remarks.PublishAsync(entryId, input, key, ct));
    }

    [HttpGet(Name = "getRemark")]
    [EndpointSummary("Открыть замечание")]
    [EndpointDescription("Преподаватель, участник команды авторов или назначенный рецензент с момента публикации. Возьмите remarks[].id из работы или рецензии. Карточка содержит проблему в remark.problem, обоснование в justification, возражение в dispute, решение по спору в resolution и отзыв в withdrawal. В task доступны текущее и исходное назначения, в taskChanges — история изменений, в attempts — история отправок. availableVersions заполняется только для исполнителя, которому разрешено предъявить исправление.")]
    public Task<RemarkCard> Get(Guid remarkId, CancellationToken ct) => remarks.GetAsync(remarkId, ct);

    [HttpPost("clarifications", Name = "clarifyRemark")]
    [EndpointSummary("Добавить уточнение к замечанию")]
    [EndpointDescription("Автор с действующим назначением до срока текущего этапа review или rework, в том числе после завершения рецензии. Передайте remark.id из карточки, её version в expectedVersion и текст в text. Исходная формулировка сохраняется, уточнения добавляются в clarifications.")]
    public Task<RemarkCard> Clarify(Guid remarkId, ClarificationInput input, CancellationToken ct) =>
        remarks.ClarifyAsync(remarkId, input, ct);

    [HttpPost("withdraw", Name = "withdrawRemark")]
    [EndpointSummary("Отозвать принятое замечание")]
    [EndpointDescription("Преподаватель до окончания rework для замечания accepted, включая просроченную задачу. Передайте version карточки в expectedVersion и основание в reason. Замечание перейдёт в rejected и перестанет мешать закрытию цикла. Отзыв появится в withdrawal, задача сохранится с task.isActive = false. Пока исправление на проверке, отзыв недоступен.")]
    public Task<RemarkCard> Withdraw(Guid remarkId, WithdrawInput input, CancellationToken ct) =>
        remarks.WithdrawAsync(remarkId, input, ct);
}
