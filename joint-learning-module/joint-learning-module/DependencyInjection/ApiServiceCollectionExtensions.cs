using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Application.Interfaces.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Models.Entities;
using Review.Api.Authentication;
using Review.Api.Documentation;
using Review.Api.Errors;
using Review.Api.Serialization;

namespace Review.Api.DependencyInjection;

internal static class ApiServiceCollectionExtensions
{
    internal static IServiceCollection AddReviewApi(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddOptions<SigningSettings>().BindConfiguration("Auth")
            .PostConfigure(settings =>
            {
                if (environment.IsDevelopment() && settings.SigningKey.Length == 0)
                    settings.SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            })
            .Validate(settings => settings.IsValid(), "Auth:SigningKey must contain a random 32-byte Base64 key.")
            .ValidateOnStart();
        services.Configure<PasswordHasherOptions>(options => options.IterationCount = 220_000);
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddSingleton<ICredentialProtection, CredentialProtection>();
        services.AddSingleton<IAccessTokens, AccessTokens>();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            foreach (var policy in new[] { "credentials", "refresh" })
                options.AddFixedWindowLimiter(policy, limiter =>
                {
                    limiter.PermitLimit = 120;
                    limiter.Window = TimeSpan.FromMinutes(1);
                });
        });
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
