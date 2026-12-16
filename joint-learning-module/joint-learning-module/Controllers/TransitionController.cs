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
    [EndpointDescription("Преподаватель. Укажите ID цикла и action=start, openReview, openRework или close для открытия сдачи, рецензирования, доработки или завершения цикла соответственно. Для openReview и close проверяются доступность и целостность PDF. В blockers вернутся причины и ID работ. Данные не меняются.")]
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

    [HttpPost("open-rework", Name = "openRework")]
    [EndpointSummary("Открыть доработку")]
    [EndpointDescription("Преподаватель на этапе review. Передайте expectedVersion из cycle.version проверки готовности openRework. Каждая рецензия должна быть явно завершена, в том числе без замечаний.")]
    public Task<Cycle> OpenRework(Guid cycleId, OpenReworkInput input, CancellationToken ct) =>
        transitions.OpenReworkAsync(cycleId, input, ct);

    [HttpPost("close", Name = "closeCycle")]
    [EndpointSummary("Завершить цикл")]
    [EndpointDescription("Преподаватель на этапе rework. Передайте expectedVersion из cycle.version проверки готовности close. Сервер повторно проверит работы, рецензии и замечания. Подтверждённые и отклонённые замечания не блокируют закрытие. При 409 ищите FILE_NOT_READY для недоступного PDF или OPEN_REMARK для незакрытого замечания в blockers.")]
    public Task<Cycle> Close(Guid cycleId, CloseInput input, CancellationToken ct) =>
        transitions.CloseAsync(cycleId, input, ct);
}
