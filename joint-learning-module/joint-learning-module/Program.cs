using Data;
using Data.Seeding;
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

        builder.Services.AddReviewModule(builder.Configuration, builder.Environment.ContentRootPath);
        builder.Services.AddReviewApi();
        return builder;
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
