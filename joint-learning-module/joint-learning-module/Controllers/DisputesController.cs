using Application.DTO.Remarks;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1/remarks/{remarkId}"), Tags("Замечания")]
public sealed class DisputesController(IDisputeService disputes) : ControllerBase
{
    [HttpPost("dispute", Name = "disputeRemark")]
    [EndpointSummary("Передать возражение преподавателю")]
    [EndpointDescription("Координатор команды авторов до срока review или rework, включая период открытой рецензии. Из карточки нового замечания возьмите remark.id и version для expectedVersion. Укажите причину в reason. Принятие и оспаривание взаимоисключающие. При конфликте перечитайте карточку.")]
    public Task<RemarkCard> Dispute(Guid remarkId, DisputeInput input, CancellationToken ct) =>
        disputes.DisputeAsync(remarkId, input, ct);

    [HttpPost("resolve", Name = "resolveDispute")]
    [EndpointSummary("Разрешить спор по замечанию")]
    [EndpointDescription("Преподаватель до срока review или rework. Для спорного замечания передайте version карточки в expectedVersion, решение в decision и обязательную причину в reason. При accept укажите assigneeId из getAssignees и будущий dueAt с часовым смещением не позже reworkDueAt включительно. При reject не задавайте исполнителя и срок. Решение сохраняется в resolution.")]
    public Task<RemarkCard> Resolve(Guid remarkId, ResolveInput input, CancellationToken ct) =>
        disputes.ResolveAsync(remarkId, input, ct);
}
