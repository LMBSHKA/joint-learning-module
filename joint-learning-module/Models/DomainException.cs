namespace Models;

public sealed class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
    public Dictionary<string, string[]>? Errors { get; init; }

    public static DomainException NotFound() => new("NOT_FOUND", "Объект не найден.");
    public static DomainException Forbidden() => new("FORBIDDEN", "Действие недоступно.");
    public static DomainException SessionExpired() => new("SESSION_EXPIRED", "Войдите в систему ещё раз.");

    public static DomainException Invalid(Dictionary<string, string[]> errors) =>
        new("VALIDATION_ERROR", "Проверьте значения полей.") { Errors = errors };
}
