using Application.DTO.Cycles;
using Application.Enums;
using Models.Enums;

namespace Application.Mapping;

internal static class NotificationMapping
{
    internal static Notification ToNotification(this HistoryItem item, Guid recipientId)
    {
        var target = item.Action switch
        {
            "close" or "closeWithExceptions" or "cancel" => NotificationTarget.Result,
            _ when item.RemarkId.HasValue => NotificationTarget.Remark,
            _ when item.EntryId.HasValue => NotificationTarget.Entry,
            _ => NotificationTarget.Cycle
        };
        var team = $"Команда «{item.Team?.Name}»";
        var remark = $"Замечание №{item.RemarkNumber}";
        var message = item.Action switch
        {
            "start" => "Открыта сдача работ.",
            "openReview" => "Открыто рецензирование.",
            "openRework" => "Открыта доработка.",
            "extendDeadline" => "Преподаватель продлил срок этапа.",
            "close" => "Цикл завершён. Доступны итоги.",
            "closeWithExceptions" => "Цикл завершён с исключениями. Доступны итоги.",
            "cancel" => "Цикл отменён. Причина указана в итогах.",
            "submitVersion" => $"{team} сдала версию {item.VersionNumber}.",
            "completeReview" when item.NoRemarks == true => "Рецензия завершена без замечаний.",
            "completeReview" => "Рецензия завершена с замечаниями.",
            "replaceAssignment" when item.Role == AssignmentRole.Coordinator => "Вам поручена координация работы.",
            "replaceAssignment" => "Вам поручено рецензирование работы.",
            "addException" when item.ExceptionTarget == IssueTarget.Work => "Оформлен пропуск работы.",
            "addException" => "Оформлен пропуск рецензии.",
            "publishRemark" => $"Опубликовано замечание №{item.RemarkNumber}.",
            "clarifyRemark" => $"Добавлено уточнение к замечанию №{item.RemarkNumber}.",
            "disputeRemark" => $"{team} оспорила замечание №{item.RemarkNumber}.",
            "resolveDispute" when item.Decision == DisputeDecision.Reject => $"{remark} отклонено преподавателем.",
            "resolveDispute" when item.CurrentUser?.Id == recipientId =>
                $"Преподаватель поручил вам исправление по замечанию №{item.RemarkNumber}.",
            "resolveDispute" => $"{remark} принято преподавателем.",
            "acceptRemark" => $"Вам поручено исправление по замечанию №{item.RemarkNumber}.",
            "reassignTask" => $"Обновлено ваше задание по замечанию №{item.RemarkNumber}.",
            "withdrawRemark" => $"{remark} отозвано преподавателем.",
            "submitAttempt" => $"Предъявлено исправление по замечанию №{item.RemarkNumber} в версии {item.VersionNumber}.",
            "returnAttempt" => $"Исправление по замечанию №{item.RemarkNumber} возвращено на доработку.",
            "confirmAttempt" => $"Исправление по замечанию №{item.RemarkNumber} подтверждено.",
            "excludeRemark" => $"{remark} перенесено в исключения.",
            _ => throw new InvalidOperationException("Неизвестный вид уведомления.")
        };
        return new Notification(item.Id, item.CreatedAt, item.Actor, item.Action, message, target, item.EntryId,
            item.Team, item.RemarkId, item.RemarkNumber, item.WorkVersionId, item.AttemptId, item.DueAt);
    }
}
