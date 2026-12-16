using System.Text.Json;
using Application.DTO.Cycles;
using Application.DTO.Teams;
using Application.Enums;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Review.Api.DTO;
using HttpJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace Review.Api.Documentation;

internal static class ApiDocumentation
{
    public static Task DescribeSchemaAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        var type = context.JsonTypeInfo.Type;
        if (type.IsEnum && schema.Enum != null)
            schema.Type = JsonSchemaType.String;
        if ((type == typeof(Counts) || type == typeof(Issue)) && schema.Properties != null)
            schema.Required = schema.Properties.Keys.ToHashSet();
        if (type == typeof(CriterionInput) && schema.Properties != null)
        {
            if (schema.Properties["position"] is OpenApiSchema position)
            {
                position.Minimum = "1";
                position.Maximum = "5";
            }
            if (schema.Properties["title"] is OpenApiSchema title)
            {
                title.MinLength = 1;
                title.MaxLength = 200;
            }
            if (schema.Properties["description"] is OpenApiSchema description)
                description.MaxLength = 2000;
        }
        if (type == typeof(EntryInput) && schema.Properties?["reason"] is OpenApiSchema reason)
            reason.MaxLength = 2000;
        if (context.JsonPropertyInfo?.Name == "expectedVersion")
            schema.Description = "Для сдачи и завершения рецензии используйте entry.version, для перехода — cycle.version. При конфликте перечитайте объект.";
        return Task.CompletedTask;
    }

    public static async Task ConfigureAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        var json = context.ApplicationServices.GetRequiredService<IOptions<HttpJsonOptions>>().Value.SerializerOptions;
        document.Info.Title = "Рецензия и доработка";
        document.Info.Description = "В примерах показан сценарий от задания 03 до итогов цикла без замечаний. " +
            "При выполнении замените условные ID, даты и версии значениями из ваших данных.";
        var schema = await context.GetOrCreateSchemaAsync(typeof(ApiError), cancellationToken: cancellationToken);
        // Use the same nullable Issue fields for readiness and transition failures.
        var blockers = (OpenApiSchema)schema.Properties!["blockers"];
        blockers.Items = new OpenApiSchemaReference(nameof(Issue), document);
        schema.Examples = [JsonSerializer.SerializeToNode(ApiExamples.Validation("createCycle"), json)!];
        document.AddComponent("ApiError", schema);
        document.AddComponent("LocalSession", new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            Description = "Вставьте токен действующей локальной сессии из инструкции запуска без префикса Bearer."
        });
        document.Security = [new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("LocalSession", document)] = []
        }];

        var examples = ApiExamples.Build();
        foreach (var operation in document.Paths.Values.SelectMany(path => path.Operations!.Values))
        {
            if (examples.TryGetValue(operation.OperationId!, out var example))
            {
                var response = operation.Responses!.Single(r => r.Key.StartsWith('2')).Value;
                response.Content!["application/json"].Example = JsonSerializer.SerializeToNode(example.Response, json);
                if (example.Request != null)
                    operation.RequestBody!.Content!["application/json"].Example = JsonSerializer.SerializeToNode(example.Request, json);
            }
            if (operation.OperationId == "submitVersion")
            {
                var key = operation.Parameters!.OfType<OpenApiParameter>().Single(p => p.In == ParameterLocation.Header);
                key.Required = true;
                key.Description = "UUID операции. Сохраните ключ и тело до получения ответа.";
            }
            if (operation.OperationId == "getVersionFile")
            {
                operation.Responses!["200"] = new OpenApiResponse
                {
                    Description = "Содержимое PDF. Имя файла передаётся в Content-Disposition: inline.",
                    Headers = new Dictionary<string, IOpenApiHeader>
                    {
                        ["Content-Disposition"] = new OpenApiHeader
                        {
                            Description = "inline с именем файла",
                            Schema = new OpenApiSchema { Type = JsonSchemaType.String }
                        }
                    },
                    Content = new Dictionary<string, OpenApiMediaType>
                    {
                        ["application/pdf"] = new OpenApiMediaType
                        {
                            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" }
                        }
                    }
                };
            }
            if (operation.OperationId == "uploadArtifact")
                operation.RequestBody = PdfRequest();

            AddErrors(operation, document, json);
        }
    }

    private static void AddErrors(OpenApiOperation operation, OpenApiDocument document, JsonSerializerOptions json)
    {
        void Describe(string status, string code, string message) =>
            Add(status, new ApiError(code, message, "0HNC:0001"));

        void Add(string status, params ApiError[] errors)
        {
            var media = new OpenApiMediaType { Schema = new OpenApiSchemaReference("ApiError", document) };
            if (errors.Length == 1)
                media.Example = JsonSerializer.SerializeToNode(errors[0], json);
            else
                media.Examples = errors.ToDictionary(e => e.Code, e => (IOpenApiExample)new OpenApiExample
                {
                    Summary = e.Message,
                    Value = JsonSerializer.SerializeToNode(e, json)
                });
            operation.Responses![status] = new OpenApiResponse
            {
                Description = string.Join(" ", errors.Select(e => e.Message)),
                Content = new Dictionary<string, OpenApiMediaType> { ["application/json"] = media }
            };
        }

        Add("400", ApiExamples.Validation(operation.OperationId));
        Describe("401", "SESSION_EXPIRED", "Войдите в систему ещё раз.");
        Describe("403", "FORBIDDEN", "Действие недоступно.");
        Describe("404", "NOT_FOUND", "Объект не найден.");
        Describe("500", "TEMPORARY_FAILURE", "Повторите запрос позже.");

        var blocked = new ApiError("TRANSITION_BLOCKED", "Действие недоступно на текущем этапе.", "0HNC:0001");
        var stale = new ApiError("VERSION_CONFLICT", "Обновите данные цикла.", "0HNC:0001") { CurrentVersion = 3 };
        switch (operation.OperationId)
        {
            case "createCycle":
                Add("409", new ApiError("CYCLE_EXISTS", "Для задания уже создан цикл.", "0HNC:0001")
                    { ExistingCycleId = ApiExamples.CycleId }, blocked);
                break;
            case "updateSettings":
            case "replaceEntries":
                Add("409", stale, blocked);
                break;
            case "completeReview":
                Add("409", stale with { Message = "Обновите данные работы." }, blocked,
                    new ApiError("DEADLINE_EXPIRED", "Срок рецензирования истёк.", "0HNC:0001"));
                break;
            case "openRework":
            case "closeCycle":
                Add("409", stale, blocked with
                {
                    Message = "Устраните препятствия для перехода.",
                    Blockers = [new Issue("MISSING_REVIEW", "Рецензент ещё не завершил проверку.", null,
                        IssueTarget.Review, Guid.Parse("00000000-0000-4000-8000-000000000014"),
                        new TeamInfo(Guid.Parse("00000000-0000-4000-8000-000000000006"), "Вектор"))]
                });
                break;
            case "getCycleResult":
                Add("409", blocked);
                break;
            case "openReview":
                Add("409", stale, blocked with
                {
                    Message = "Устраните препятствия для перехода.",
                    Blockers = [new Issue("MISSING_WORK", "Команда ещё не сдала работу.", null,
                        IssueTarget.Work, Guid.Parse("00000000-0000-4000-8000-000000000014"),
                        new TeamInfo(Guid.Parse("00000000-0000-4000-8000-000000000006"), "Вектор"))]
                });
                break;
            case "startCycle":
                Add("409", stale, blocked with
                {
                    Message = "Исправьте настройки запуска.",
                    Blockers = [new Issue("MISSING_TEAMS", "Выберите команды.", "entries")]
                });
                break;
            case "getVersionFile":
                Add("409", new ApiError("FILE_NOT_READY", "Файл временно недоступен.", "0HNC:0001"),
                    new ApiError("FILE_QUARANTINED", "Файл изолирован.", "0HNC:0001"));
                break;
            case "submitVersion":
                Add("409", stale with { Message = "Обновите данные работы." }, blocked,
                    new ApiError("FILE_NOT_READY", "Дождитесь успешной проверки PDF.", "0HNC:0001"),
                    new ApiError("FILE_QUARANTINED", "Загрузите другой PDF.", "0HNC:0001"),
                    new ApiError("IDEMPOTENCY_CONFLICT", "Ключ использован для другой сдачи.", "0HNC:0001"),
                    new ApiError("DEADLINE_EXPIRED", "Срок сдачи истёк.", "0HNC:0001"));
                break;
            case "uploadArtifact":
                Add("409", new ApiError("DEADLINE_EXPIRED", "Срок сдачи истёк.", "0HNC:0001"), blocked);
                Describe("413", "FILE_TOO_LARGE", "Размер PDF не должен превышать 20 МиБ.");
                Describe("415", "UNSUPPORTED_FILE_TYPE", "Выберите файл PDF.");
                break;
        }
    }

    private static OpenApiRequestBody PdfRequest() => new()
    {
        Required = true,
        Content = new Dictionary<string, OpenApiMediaType>
        {
            ["multipart/form-data"] = new OpenApiMediaType
            {
                Schema = new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    Required = new HashSet<string> { "file" },
                    Properties = new Dictionary<string, IOpenApiSchema>
                    {
                        ["file"] = new OpenApiSchema
                        {
                            Type = JsonSchemaType.String,
                            Format = "binary",
                            Description = "Один PDF от 1 байта до 20 МиБ, имя файла до 200 символов."
                        }
                    }
                },
                Encoding = new Dictionary<string, OpenApiEncoding>
                {
                    ["file"] = new OpenApiEncoding { ContentType = "application/pdf" }
                }
            }
        }
    };
}
