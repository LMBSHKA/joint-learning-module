using Application.DTO.Remarks;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1/remarks/{remarkId}"), Tags("Замечания")]
public sealed class RemarkTasksController(IRemarkTaskService tasks) : ControllerBase
{
    [HttpGet("assignees", Name = "getAssignees")]
    [EndpointSummary("Выбрать исполнителя замечания")]
    [EndpointDescription("Координатор для нового замечания или преподаватель для спорного до срока review или rework. На этапе rework координатор также может изменить задачу принятого замечания. Передайте remark.id из карточки. Ответ содержит активных участников команды авторов, версию замечания и предельный срок доработки.")]
    public Task<AssigneeOptions> Assignees(Guid remarkId, CancellationToken ct) =>
        tasks.AssigneesAsync(remarkId, ct);

    [HttpPost("accept", Name = "acceptRemark")]
    [EndpointSummary("Принять замечание и назначить исполнителя")]
    [EndpointDescription("Координатор до срока review или rework, в том числе до завершения рецензии. Из getAssignees передайте version в expectedVersion и assignees[].id в assigneeId. Срок dueAt с часовым смещением должен быть в будущем и не позже reworkDueAt включительно. Задача и решение сохраняются вместе.")]
    public Task<RemarkCard> Accept(Guid remarkId, AcceptRemarkInput input, CancellationToken ct) =>
        tasks.AcceptAsync(remarkId, input, ct);

    [HttpPost("reassign", Name = "reassignTask")]
    [EndpointSummary("Изменить исполнителя или срок задачи")]
    [EndpointDescription("Координатор для замечания accepted до окончания rework. Передайте version из getAssignees в expectedVersion, причину в reason и измените assigneeId, dueAt или оба поля. Выберите активного участника из assignees. Итоговый срок должен быть в будущем и не позже reworkDueAt включительно. У просроченной задачи обязательно обновите срок. Право предъявления исправления переходит к новому исполнителю.")]
    public Task<RemarkCard> Reassign(Guid remarkId, ReassignInput input, CancellationToken ct) =>
        tasks.ReassignAsync(remarkId, input, ct);
}
