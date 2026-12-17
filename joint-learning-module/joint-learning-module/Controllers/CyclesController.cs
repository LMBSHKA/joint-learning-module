using Application.DTO.Cycles;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1/cycles"), Tags("Вход в модуль и обзор")]
public sealed class CyclesController(ICycleQueries cycles) : ControllerBase
{
    [HttpGet(Name = "getMyCycles")]
    [EndpointSummary("Мои циклы")]
    [EndpointDescription("Возьмите courseId из courses[].course.id в /me. Преподаватель видит все этапы и доступные задания. Студент видит свои циклы после запуска.")]
    public Task<MyCycles> List([FromQuery, BindRequired] Guid courseId, CancellationToken ct) =>
        cycles.ListAsync(courseId, ct);

    [HttpGet("{cycleId}", Name = "getCycle")]
    [EndpointSummary("Обзор цикла")]
    [EndpointDescription("Возьмите ID из items[].cycle.id. Для преподавателя доступны все работы и история продлений в extensions, для студента после запуска — работы своей команды и назначенные проверки. Поле nextDueAt показывает актуальный срок текущего этапа.")]
    public Task<Cycle> Get(Guid cycleId, CancellationToken ct) => cycles.GetAsync(cycleId, ct);

    [HttpGet("{cycleId}/result", Name = "getCycleResult")]
    [EndpointSummary("Получить сводку и итог цикла")]
    [EndpointDescription("Возьмите ID из обзора цикла. На этапе rework преподавателю доступна предварительная сводка с closedAt=null. После закрытия участники видят только доступные им работы, счётчики и исключения. counts.confirmed показывает число подтверждённых замечаний, counts.rejected — отклонённых, counts.open — незакрытых. В exceptions перечислены основания, команды и номера замечаний, в counts.exceptions — их число. При завершении с исключениями cycle.state равно completedWithExceptions.")]
    public Task<CycleResult> Result(Guid cycleId, CancellationToken ct) => cycles.ResultAsync(cycleId, ct);
}
