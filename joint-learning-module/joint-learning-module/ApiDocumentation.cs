using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Review.Api;

internal static class ApiDocumentation
{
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
    }
}
