using System.Text.Json.Nodes;
using Application.Cycles;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Review.Api;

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
        }
        if (context.JsonPropertyInfo?.Name == "expectedVersion")
            schema.Description = "Версия из последнего чтения cycle.version. При конфликте обновите данные.";
        return Task.CompletedTask;
    }

    public static async Task ConfigureAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        document.Info.Title = "Рецензия и доработка";
        var schema = await context.GetOrCreateSchemaAsync(typeof(ApiError), cancellationToken: cancellationToken);
        schema.Examples = [new JsonObject
        {
            ["code"] = "VALIDATION_ERROR",
            ["message"] = "Проверьте значения полей.",
            ["traceId"] = "0HNC:0001",
            ["errors"] = new JsonObject { ["title"] = new JsonArray("Укажите название.") }
        }];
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

        foreach (var path in document.Paths.Values)
        foreach (var operation in path.Operations!.Values)
        {
            AddError(operation, document, "400", "VALIDATION_ERROR", "Проверьте значения полей.");
            AddError(operation, document, "401", "SESSION_EXPIRED", "Войдите в систему ещё раз.");
            AddError(operation, document, "403", "FORBIDDEN", "Действие недоступно.");
            AddError(operation, document, "404", "NOT_FOUND", "Объект не найден.");
            if (operation.OperationId == "createCycle")
                AddError(operation, document, "409", "CYCLE_EXISTS", "Для задания уже создан цикл.");
            if (operation.OperationId is "updateSettings" or "replaceEntries" or "startCycle")
                AddError(operation, document, "409", "VERSION_CONFLICT", "Обновите данные цикла.");
            if (operation.OperationId == "uploadArtifact")
            {
                operation.RequestBody = new OpenApiRequestBody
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
                                        Description = "Один PDF от 1 байта до 20 МиБ."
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
                AddError(operation, document, "409", "DEADLINE_EXPIRED", "Срок сдачи истёк.");
                AddError(operation, document, "413", "FILE_TOO_LARGE", "Размер PDF не должен превышать 20 МиБ.");
                AddError(operation, document, "415", "UNSUPPORTED_FILE_TYPE", "Выберите файл PDF.");
            }
            AddError(operation, document, "500", "TEMPORARY_FAILURE", "Повторите запрос позже.");
        }
    }

    private static void AddError(OpenApiOperation operation, OpenApiDocument document, string status,
        string code, string message)
    {
        operation.Responses![status] = new OpenApiResponse
        {
            Description = message,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["application/json"] = new OpenApiMediaType
                {
                    Schema = new OpenApiSchemaReference("ApiError", document),
                    Example = new JsonObject { ["code"] = code, ["message"] = message, ["traceId"] = "0HNC:0001" }
                }
            }
        };
    }
}
