using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Review.Api.Authentication;
using Review.Api.Documentation;
using Review.Api.Errors;
using Review.Api.Serialization;

namespace Review.Api.DependencyInjection;

internal static class ApiServiceCollectionExtensions
{
    internal static IServiceCollection AddReviewApi(this IServiceCollection services)
    {
        services.AddAuthentication("Bearer")
            .AddScheme<AuthenticationSchemeOptions, SessionHandler>("Bearer", _ => { });
        services.ConfigureHttpJsonOptions(options => ConfigureJson(options.SerializerOptions));
        services.AddControllers(options => options.Filters.Add(new ProducesAttribute("application/json")))
            .AddJsonOptions(options =>
            {
                ConfigureJson(options.JsonSerializerOptions);
                options.JsonSerializerOptions.Converters.Add(new OffsetTimeConverter());
            })
            .ConfigureApiBehaviorOptions(options =>
            {
                options.SuppressMapClientErrors = true;
                options.InvalidModelStateResponseFactory = ApiErrors.Validation;
            });
        services.AddOpenApi(options =>
        {
            options.AddSchemaTransformer(ApiDocumentation.DescribeSchemaAsync);
            options.AddDocumentTransformer(ApiDocumentation.ConfigureAsync);
        });
        return services;
    }

    private static void ConfigureJson(JsonSerializerOptions options)
    {
        options.RespectRequiredConstructorParameters = true;
        options.RespectNullableAnnotations = true;
        options.NumberHandling = JsonNumberHandling.Strict;
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
    }
}
