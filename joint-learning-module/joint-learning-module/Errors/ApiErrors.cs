using System.Text.Json;
using Application.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Models.Exceptions;
using Review.Api.DTO;

namespace Review.Api.Errors;

internal static class ApiErrors
{
    public static IActionResult Validation(ActionContext context)
    {
        var fields = context.ModelState.Where(p => p.Value?.Errors.Count > 0)
            .Select(p => FieldPath(p.Key))
            .Distinct()
            .ToDictionary(key => key, _ => new[] { "Укажите корректное значение." });

        return new BadRequestObjectResult(From(context.HttpContext, DomainException.Invalid(fields)));
    }

    private static string FieldPath(string path)
    {
        path = path.TrimStart('$', '.');
        return path.Length == 0 ? "body" :
            string.Join('.', path.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
    }

    public static Task HandleAsync(HttpContext context)
    {
        var failure = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        if (failure is DomainException error)
        {
            context.Response.StatusCode = error.Code switch
            {
                "VALIDATION_ERROR" => 400,
                "SESSION_EXPIRED" or "INVALID_CREDENTIALS" => 401,
                "RATE_LIMITED" => 429,
                "FORBIDDEN" => 403,
                "NOT_FOUND" => 404,
                "FILE_TOO_LARGE" => 413,
                "UNSUPPORTED_FILE_TYPE" => 415,
                _ => 409
            };
            return context.Response.WriteAsJsonAsync(From(context, error));
        }

        context.Response.StatusCode = failure is BadHttpRequestException badRequest ? badRequest.StatusCode : 500;
        return WriteStatusAsync(context);
    }

    public static Task WriteStatusAsync(HttpContext context)
    {
        var auth = context.Request.Path.StartsWithSegments("/api/v1/auth");
        var (code, message) = context.Response.StatusCode switch
        {
            400 => ("VALIDATION_ERROR", "Проверьте формат запроса."),
            401 => ("SESSION_EXPIRED", "Войдите в систему ещё раз."),
            403 => ("FORBIDDEN", "Действие недоступно."),
            404 => ("NOT_FOUND", "Объект не найден."),
            405 => ("METHOD_NOT_ALLOWED", "Метод не поддерживается."),
            413 when auth => ("REQUEST_TOO_LARGE", "Размер запроса не должен превышать 8 КиБ."),
            415 when auth => ("UNSUPPORTED_MEDIA_TYPE", "Используйте application/json."),
            413 => ("FILE_TOO_LARGE", "Превышен размер файла."),
            415 => ("UNSUPPORTED_FILE_TYPE", "Формат данных не поддерживается."),
            429 => ("RATE_LIMITED", "Слишком много попыток. Повторите позже."),
            _ => ("TEMPORARY_FAILURE", "Повторите запрос позже.")
        };
        return context.Response.WriteAsJsonAsync(new ApiError(code, message, context.TraceIdentifier));
    }

    private static ApiError From(HttpContext context, DomainException error) =>
        new(error.Code, error.Message, context.TraceIdentifier)
        {
            Errors = error.Errors,
            CurrentVersion = error.CurrentVersion,
            ExistingCycleId = error.ExistingCycleId,
            Blockers = (error as TransitionBlockedException)?.Blockers
        };
}
