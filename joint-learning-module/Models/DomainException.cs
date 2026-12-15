namespace Models;

public sealed class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
    public Dictionary<string, string[]>? Errors { get; init; }

    public static DomainException Invalid(Dictionary<string, string[]> errors) =>
        new("VALIDATION_ERROR", "Проверьте значения полей.") { Errors = errors };
}
