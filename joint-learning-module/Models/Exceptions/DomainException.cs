namespace Models.Exceptions;

public class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
    public Dictionary<string, string[]>? Errors { get; init; }

    public Guid? ExistingCycleId { get; init; }

    public static DomainException CycleExists(Guid id) =>
        new("CYCLE_EXISTS", "Для задания уже создан цикл.") { ExistingCycleId = id };

    public static DomainException Blocked() =>
        new("TRANSITION_BLOCKED", "Действие недоступно на текущем этапе.");

    public int? CurrentVersion { get; init; }

    public static DomainException Conflict(int version) =>
        new("VERSION_CONFLICT", "Объект изменился. Обновите данные.") { CurrentVersion = version };

    public static DomainException UnsupportedFile() =>
        new("UNSUPPORTED_FILE_TYPE", "Выберите файл PDF.");

    public static DomainException FileTooLarge() =>
        new("FILE_TOO_LARGE", "Размер PDF не должен превышать 20 МиБ.");

    public static DomainException NotFound() => new("NOT_FOUND", "Объект не найден.");
    public static DomainException Forbidden() => new("FORBIDDEN", "Действие недоступно.");
    public static DomainException SessionExpired() => new("SESSION_EXPIRED", "Войдите в систему ещё раз.");

    public static DomainException Invalid(Dictionary<string, string[]> errors) =>
        new("VALIDATION_ERROR", "Проверьте значения полей.") { Errors = errors };
}
