using Application.DTO.Cycles;
using Application.Enums;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1/cycles/{cycleId}"), Tags("Настройка цикла и управление")]
public sealed class TransitionController(ITransitionService transitions) : ControllerBase
{
    [HttpGet("readiness", Name = "checkReadiness")]
    [EndpointSummary("Проверить готовность к переходу")]
    [EndpointDescription("Преподаватель. Укажите ID цикла и action=start для открытия сдачи или action=openReview для начала проверки. В blockers вернутся причины и ID несданных работ. Данные не меняются.")]
    public Task<Readiness> Check(Guid cycleId, [FromQuery, BindRequired] Transition action, CancellationToken ct) =>
        transitions.CheckAsync(cycleId, action, ct);

    [HttpPost("start", Name = "startCycle")]
    [EndpointSummary("Открыть сдачу")]
    [EndpointDescription("Преподаватель, черновик. Передайте expectedVersion из cycle.version. При повторной проверке возможны 409 TRANSITION_BLOCKED с blockers или VERSION_CONFLICT.")]
    public Task<Cycle> Start(Guid cycleId, StartInput input, CancellationToken ct) =>
        transitions.StartAsync(cycleId, input, ct);

    [HttpPost("open-review", Name = "openReview")]
    [EndpointSummary("Открыть рецензирование")]
    [EndpointDescription("Преподаватель на этапе сдачи. Передайте expectedVersion из cycle.version проверки готовности openReview. Сервер повторно проверит работы и закрепит v1 каждой команды одной транзакцией.")]
    public Task<Cycle> OpenReview(Guid cycleId, OpenReviewInput input, CancellationToken ct) =>
        transitions.OpenReviewAsync(cycleId, input, ct);
}
