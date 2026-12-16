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
}
