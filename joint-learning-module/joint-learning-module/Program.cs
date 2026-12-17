using Data;
using Data.Seeding;
using Microsoft.EntityFrameworkCore;
using Review.Api.DependencyInjection;
using Review.Api.Errors;
using Scalar.AspNetCore;

namespace Review.Api;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = CreateBuilder(args);
        await using var app = Build(builder);
        var migrate = app.Configuration.GetValue<bool>("Database:ApplyMigrations");
        var seed = app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("SeedDemo");
        if (migrate || seed)
        {
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ReviewDb>();
            if (migrate)
                await db.Database.MigrateAsync();
            if (seed)
                await DemoData.SeedAsync(db);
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

        builder.Services.AddReviewModule(builder.Configuration, builder.Environment.ContentRootPath);
        builder.Services.AddReviewApi();
        return builder;
    }

    public static WebApplication Build(WebApplicationBuilder builder)
    {
        var app = builder.Build();
        app.UseExceptionHandler(handler => handler.Run(ApiErrors.HandleAsync));
        app.UseStatusCodePages(context => ApiErrors.WriteStatusAsync(context.HttpContext));

        var showDocs = app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing");
        if (app.Configuration.GetValue("Documentation:Enabled", showDocs))
        {
            var prefix = app.Environment.IsProduction() ? "/joint-learning" : "";
            var document = prefix + "/openapi/{documentName}.json";
            app.MapOpenApi(document);
            app.MapScalarApiReference(prefix + "/scalar", options =>
                options.WithOpenApiRoutePattern(document).DisableDefaultFonts());
        }

        app.UseHttpsRedirection();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        return app;
    }
}
