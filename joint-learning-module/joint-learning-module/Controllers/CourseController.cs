using Application.DTO.Courses;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1"), Tags("Вход в модуль и обзор")]
public sealed class CourseController(ICourseService courses) : ControllerBase
{
    [HttpGet("me", Name = "getMe")]
    [EndpointSummary("Мой профиль и курсы")]
    [EndpointDescription("Активная локальная сессия. Возвращает courseId в courses[].course.id на любом этапе.")]
    public Task<Me> Me(CancellationToken ct) => courses.GetMeAsync(ct);

    [HttpGet("assignments/{assignmentId}", Name = "getAssignment")]
    [EndpointSummary("Условия задания")]
    [EndpointDescription("Участник курса на любом этапе. ID задания 03 в демо — 00000000-0000-4000-8000-000000000003.")]
    public Task<AssignmentCard> Assignment(Guid assignmentId, CancellationToken ct) =>
        courses.GetAssignmentAsync(assignmentId, ct);
}
