using Application.DTO.Cycles;
using Application.Enums;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Review.Api.Controllers;

[ApiController, Authorize, Route("api/v1/cycles/{cycleId}"), Tags("Настройка цикла и управление")]
public sealed class TransitionController(ITransitionService transitions, IReviewExceptionService exceptions) : ControllerBase
{
    [HttpGet("readiness", Name = "checkReadiness")]
    [EndpointSummary("Проверить готовность к переходу")]
    [EndpointDescription("Преподаватель. Укажите ID цикла и action=start, openReview, openRework, close или closeWithExceptions. Для открытия рецензирования и обоих способов закрытия проверяются сданные PDF. В blockers вернутся причины и ID объектов, в exceptions — оформленные исключения. Для закрытия в openRemarks перечислены незавершённые замечания с командой, номером и версией. Проверка ничего не меняет.")]
    public Task<Readiness> Check(Guid cycleId, [FromQuery, BindRequired] Transition action, CancellationToken ct) =>
        transitions.CheckAsync(cycleId, action, ct);

    [HttpPost("exceptions", Name = "addException")]
    [EndpointSummary("Оформить пропуск работы или рецензии")]
    [EndpointDescription("Преподаватель до или после срока текущего этапа. Из checkReadiness передайте cycle.version в expectedVersion и поля targetType и targetId препятствия. При MISSING_WORK на сдаче укажите work, при MISSING_REVIEW на рецензировании — review. В обоих случаях targetId равен ID работы. Для каждого пропуска укажите основание в reason. Ответ содержит обновлённую готовность. Переход выполняется отдельной командой.")]
    public Task<Readiness> AddException(Guid cycleId, AddExceptionInput input, CancellationToken ct) =>
        exceptions.AddAsync(cycleId, input, ct);

    [HttpPost("start", Name = "startCycle")]
    [EndpointSummary("Открыть сдачу")]
    [EndpointDescription("Преподаватель, черновик. Передайте expectedVersion из cycle.version. При повторной проверке возможны 409 TRANSITION_BLOCKED с blockers или VERSION_CONFLICT.")]
    public Task<Cycle> Start(Guid cycleId, StartInput input, CancellationToken ct) =>
        transitions.StartAsync(cycleId, input, ct);

    [HttpPost("open-review", Name = "openReview")]
    [EndpointSummary("Открыть рецензирование")]
    [EndpointDescription("Преподаватель на этапе сдачи. Передайте expectedVersion из cycle.version проверки готовности openReview. Сервер повторно проверит работы и закрепит сданные v1 одной транзакцией. При пропуске работы reviewVersionId останется пустым.")]
    public Task<Cycle> OpenReview(Guid cycleId, OpenReviewInput input, CancellationToken ct) =>
        transitions.OpenReviewAsync(cycleId, input, ct);

    [HttpPost("open-rework", Name = "openRework")]
    [EndpointSummary("Открыть доработку")]
    [EndpointDescription("Преподаватель на этапе review. Передайте expectedVersion из cycle.version проверки готовности openRework. Для каждой работы нужна завершённая рецензия или отдельное основание её пропуска, даже если сама работа не сдана.")]
    public Task<Cycle> OpenRework(Guid cycleId, OpenReworkInput input, CancellationToken ct) =>
        transitions.OpenReworkAsync(cycleId, input, ct);

    [HttpPost("close", Name = "closeCycle")]
    [EndpointSummary("Завершить цикл")]
    [EndpointDescription("Преподаватель на этапе rework. Передайте expectedVersion из cycle.version проверки готовности close. Сервер повторно проверит работы, рецензии и замечания. При 409 ищите EXCEPTIONS_EXIST для цикла с исключениями, FILE_NOT_READY для недоступного PDF или OPEN_REMARK для незакрытого замечания.")]
    public Task<Cycle> Close(Guid cycleId, CloseInput input, CancellationToken ct) =>
        transitions.CloseAsync(cycleId, input, ct);

    [HttpPost("close-with-exceptions", Name = "closeWithExceptions")]
    [EndpointSummary("Завершить цикл с исключениями")]
    [EndpointDescription("Преподаватель на этапе rework. Проверьте readiness?action=closeWithExceptions. В expectedVersion передайте cycle.version. Для каждого элемента openRemarks добавьте в exceptions его remarkId, version в expectedVersion и отдельную причину в reason. Если остались только оформленные пропуски, передайте пустой массив. При отсутствии исключений используйте close. При конфликте перечитайте готовность. Все изменения сохраняются вместе.")]
    public Task<Cycle> CloseWithExceptions(Guid cycleId, CloseWithExceptionsInput input, CancellationToken ct) =>
        transitions.CloseWithExceptionsAsync(cycleId, input, ct);

    [HttpPost("cancel", Name = "cancelCycle")]
    [EndpointSummary("Отменить запущенный цикл")]
    [EndpointDescription("Преподаватель на этапе submission, review или rework, в том числе после истечения срока. Укажите версию цикла в expectedVersion и общую причину отмены в reason (1–2000 символов). Открытые замечания станут исключениями с этой причиной, задачи прекратятся. Доступно только чтение. При повторе сервер вернёт 409 без новых событий. Проверьте итог в getCycleResult.")]
    public Task<Cycle> Cancel(Guid cycleId, CancelInput input, CancellationToken ct) =>
        transitions.CancelAsync(cycleId, input, ct);
}
