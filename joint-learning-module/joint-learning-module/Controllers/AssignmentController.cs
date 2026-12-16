using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.DTO.Teams;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1"), Tags("Настройка цикла и управление")]
public sealed class AssignmentController(ITeamDirectory teams, IAssignmentService assignments) : ControllerBase
{
    [HttpGet("courses/{courseId}/teams", Name = "getTeamOptions")]
    [EndpointSummary("Команды и кандидаты")]
    [EndpointDescription("Преподаватель на любом этапе. Возьмите courseId из /me. Передайте authorTeamId из teams[].id, чтобы получить кандидатов и причины ограничений.")]
    public Task<TeamOptions> Teams(Guid courseId, [FromQuery] Guid? authorTeamId, CancellationToken ct) =>
        teams.OptionsAsync(courseId, authorTeamId, ct);

    [HttpPut("cycles/{cycleId}/entries", Name = "replaceEntries")]
    [EndpointSummary("Назначить команды и проверяющих")]
    [EndpointDescription("Преподаватель, черновик. Заменяет весь список. Передайте expectedVersion из cycle.version, ID из кандидатов и основание до 2000 символов.")]
    public Task<Settings> Replace(Guid cycleId, UpdateEntries input, CancellationToken ct) =>
        assignments.ReplaceAsync(cycleId, input, ct);

    [HttpPost("entries/{entryId}/replacements", Name = "replaceAssignment")]
    [EndpointSummary("Заменить координатора или рецензента работы")]
    [EndpointDescription("Преподаватель до срока текущего этапа submission, review или rework. Передайте entry.version в expectedVersion, coordinator или reviewer в role, основание в reason и user.id другого подходящего кандидата из getTeamOptions в userId. Прежнее назначение завершается сразу. Авторство и зачёт завершённой рецензии сохраняются. Ответ содержит обновлённую работу и историю replacements.")]
    public Task<Entry> ReplaceAssignment(Guid entryId, ReplacementInput input, CancellationToken ct) =>
        assignments.ReplaceAssignmentAsync(entryId, input, ct);
}
