using System.Text.Json;
using System.Text.Json.Serialization;
using Application;
using Application.Cycles;
using Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

namespace Review.Api;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = CreateBuilder(args);
        await using var app = Build(builder);
        if (app.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("SeedDemo"))
        {
            await using var scope = app.Services.CreateAsyncScope();
            await DemoData.SeedAsync(scope.ServiceProvider.GetRequiredService<ReviewDb>());
        }
        await app.RunAsync();
    }

    public static WebApplicationBuilder CreateBuilder(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ApplicationName = typeof(Program).Assembly.GetName().Name
        });

        builder.Services.AddDbContext<ReviewDb>(options =>
            options.UseNpgsql(builder.Configuration.GetConnectionString("Review")));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddAuthentication("Bearer")
            .AddScheme<AuthenticationSchemeOptions, SessionHandler>("Bearer", _ => { });
        builder.Services.AddScoped<CourseAccessService>();
        builder.Services.AddScoped<ICourseService, CourseService>();
        builder.Services.AddScoped<AuditTrail>();
        builder.Services.AddScoped<DraftService>();
        builder.Services.AddScoped<IDraftService>(provider => provider.GetRequiredService<DraftService>());
        builder.Services.AddScoped<TeamDirectory>();
        builder.Services.AddScoped<ITeamDirectory>(provider => provider.GetRequiredService<TeamDirectory>());
        builder.Services.AddScoped<CycleViews>();
        builder.Services.AddScoped<CycleQueries>();
        builder.Services.AddScoped<ICycleQueries>(provider => provider.GetRequiredService<CycleQueries>());
        builder.Services.AddScoped<IAssignmentService, AssignmentService>();
        builder.Services.AddScoped<ITransitionService, TransitionService>();
        builder.Services.AddScoped<IArtifactService, ArtifactService>();
        builder.Services.AddSingleton<IPdfStore>(new PdfStore(
            Path.Combine(builder.Environment.ContentRootPath, "App_Data", "artifacts")));
        builder.Services.ConfigureHttpJsonOptions(options => ConfigureJson(options.SerializerOptions));
        builder.Services.AddControllers(options => options.Filters.Add(new Microsoft.AspNetCore.Mvc.ProducesAttribute("application/json")))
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
        builder.Services.AddOpenApi(options =>
        {
            options.AddSchemaTransformer(ApiDocumentation.DescribeSchemaAsync);
            options.AddDocumentTransformer(ApiDocumentation.ConfigureAsync);
        });
        return builder;
    }

    private static void ConfigureJson(JsonSerializerOptions options)
    {
        options.RespectRequiredConstructorParameters = true;
        options.RespectNullableAnnotations = true;
        options.NumberHandling = JsonNumberHandling.Strict;
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
    }

    public static WebApplication Build(WebApplicationBuilder builder)
    {
        var app = builder.Build();
        app.UseExceptionHandler(handler => handler.Run(ApiErrors.HandleAsync));
        app.UseStatusCodePages(context => ApiErrors.WriteStatusAsync(context.HttpContext));

        if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))
        {
            app.MapOpenApi();
            app.MapScalarApiReference(options => options.DisableDefaultFonts());
        }

        app.UseHttpsRedirection();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        return app;
    }
}
