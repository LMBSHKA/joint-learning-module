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
    [EndpointDescription("Возьмите ID из items[].cycle.id. Для преподавателя доступны все работы, для студента после запуска — работы своей команды и назначенные проверки.")]
    public Task<Cycle> Get(Guid cycleId, CancellationToken ct) => cycles.GetAsync(cycleId, ct);
}
