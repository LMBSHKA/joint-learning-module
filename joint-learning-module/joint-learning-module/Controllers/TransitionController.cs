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
    [EndpointSummary("Проверить готовность к запуску")]
    [EndpointDescription("Преподаватель, черновик. Укажите cycle.id из настроек и action=start. Проверка не меняет данные.")]
    public Task<Readiness> Check(Guid cycleId, [FromQuery, BindRequired] Transition action, CancellationToken ct) =>
        transitions.CheckAsync(cycleId, ct);

    [HttpPost("start", Name = "startCycle")]
    [EndpointSummary("Открыть сдачу")]
    [EndpointDescription("Преподаватель, черновик. Передайте expectedVersion из cycle.version. При повторной проверке возможны 409 TRANSITION_BLOCKED с blockers или VERSION_CONFLICT.")]
    public Task<Cycle> Start(Guid cycleId, StartInput input, CancellationToken ct) =>
        transitions.StartAsync(cycleId, input, ct);
}
