using Application.DTO.Cycles;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1"), Tags("Настройка цикла и управление")]
public sealed class SettingsController(IDraftService drafts) : ControllerBase
{
    [HttpPost("assignments/{assignmentId}/cycles", Name = "createCycle")]
    [EndpointSummary("Создать черновик цикла")]
    [EndpointDescription("Преподаватель. ID из карточки задания. Три срока с часовым смещением и критерии с уникальными позициями 1–5, название до 200 символов. При повторе 409 и existingCycleId.")]
    [ProducesResponseType<Settings>(201)]
    public async Task<ActionResult<Settings>> Create(Guid assignmentId, SettingsInput input, CancellationToken ct)
    {
        var settings = await drafts.CreateAsync(assignmentId, input, ct);
        return CreatedAtAction(nameof(Get), new { cycleId = settings.Cycle.Id }, settings);
    }

    [HttpGet("cycles/{cycleId}/settings", Name = "getSettings")]
    [EndpointSummary("Открыть настройки цикла")]
    [EndpointDescription("Преподаватель. ID из assignment.cycle.id или ответа на создание. Изменения разрешены до запуска.")]
    public Task<Settings> Get(Guid cycleId, CancellationToken ct) => drafts.GetAsync(cycleId, ct);

    [HttpPut("cycles/{cycleId}/settings", Name = "updateSettings")]
    [EndpointSummary("Заменить сроки и критерии")]
    [EndpointDescription("Преподаватель, черновик. Передайте expectedVersion из cycle.version последних настроек и все критерии.")]
    public Task<Settings> Update(Guid cycleId, UpdateSettings input, CancellationToken ct) =>
        drafts.UpdateAsync(cycleId, input, ct);
}
