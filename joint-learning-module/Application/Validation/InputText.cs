namespace Application.Validation;

internal static class InputText
{
    internal static bool IsValid(string? value, int maxLength) =>
        !string.IsNullOrWhiteSpace(value) && !value.Contains('\0') && value.Trim().Length <= maxLength;
}
