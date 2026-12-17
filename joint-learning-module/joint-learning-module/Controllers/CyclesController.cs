using Application.DTO.Cycles;
using Application.Enums;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Models.Enums;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1/cycles"), Tags("Вход в модуль и обзор")]
public sealed class CyclesController(ICycleQueries cycles, ICycleEvents events) : ControllerBase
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

    [HttpGet("{cycleId}/queue", Name = "getCycleQueue")]
    [EndpointSummary("Получить очередь работ и замечаний")]
    [EndpointDescription("Возьмите cycleId из items[].cycle.id в getMyCycles. Преподаватель видит все работы с черновика, участник — работу своей команды с запуска цикла, действующий рецензент — назначенную работу после закрепления версии. После завершения или отмены чтение доступно при сохранении прав. Фильтры teamId и reviewState выбирают команду авторов и состояние рецензии. noRemarks=true означает явное завершение без замечаний. До завершения noRemarks=null. Фильтры state и overdue отбирают замечания, сохраняя их номера, и скрывают работы без совпадений. При state=accepted и overdue=true истёк срок исполнителя dueAt. Срок этапа указан отдельно в nextDueAt. Для карточки замечания возьмите remarks[].id.")]
    public Task<CycleQueue> Queue(Guid cycleId, [FromQuery] RemarkState? state, [FromQuery] ReviewState? reviewState,
        [FromQuery] Guid? teamId, [FromQuery] bool? overdue, CancellationToken ct) =>
        cycles.QueueAsync(cycleId, state, reviewState, teamId, overdue, ct);

    [HttpGet("{cycleId}/history", Name = "getCycleHistory")]
    [EndpointSummary("Получить журнал цикла, работы или замечания")]
    [EndpointDescription("Возьмите cycleId из items[].cycle.id в getMyCycles. Преподаватель читает журнал с черновика, участник — события своей работы с запуска, действующий рецензент — события назначенной работы после закрепления версии. Завершение и отмена сохраняют чтение при наличии прав. Из getCycleQueue передайте entryId из entries[].entry.id для истории работы с замечаниями или remarkId из remarks[].id для одного замечания. Для недоступных объектов и несовместимой пары вернётся 404. Порядок от ранних событий к поздним, при равном createdAt — по id.")]
    public Task<CycleHistory> History(Guid cycleId, [FromQuery] Guid? entryId, [FromQuery] Guid? remarkId,
        CancellationToken ct) => events.HistoryAsync(cycleId, entryId, remarkId, ct);

    [HttpGet("{cycleId}/notifications", Name = "getCycleNotifications")]
    [EndpointSummary("Получить входящие уведомления по циклу")]
    [EndpointDescription("Возьмите cycleId из items[].cycle.id в getMyCycles. Преподаватель имеет доступ с черновика, участник — по своей работе с запуска, действующий рецензент — по назначенной работе после закрепления версии. После завершения и отмены чтение сохраняется при наличии прав. Входящие пересчитываются при каждом чтении. Собственные действия исключены. Порядок по убыванию createdAt и id. По target откройте обзор cycle, работу entry по entryId, замечание remark по remarkId или итог result.")]
    public Task<CycleNotifications> Notifications(Guid cycleId, CancellationToken ct) =>
        events.NotificationsAsync(cycleId, ct);

    [HttpGet("{cycleId}/result", Name = "getCycleResult")]
    [EndpointSummary("Получить сводку и итог цикла")]
    [EndpointDescription("Возьмите ID из обзора цикла. На этапе rework преподавателю доступна предварительная сводка с closedAt=null. После закрытия участники видят только доступные им работы, счётчики и исключения. counts.confirmed показывает число подтверждённых замечаний, counts.rejected — отклонённых, counts.open — незакрытых. В exceptions перечислены основания, команды и номера замечаний, в counts.exceptions — их число. Итог в cycle.state — completed, completedWithExceptions или cancelled. При отмене closedAt содержит время отмены, cancellationReason — общую причину. Незавершённая проверка закреплённой версии получит reviewState=cancelled. Для остальных итогов cancellationReason=null.")]
    public Task<CycleResult> Result(Guid cycleId, CancellationToken ct) => cycles.ResultAsync(cycleId, ct);
}
