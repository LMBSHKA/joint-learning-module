using Data;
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
        builder.Services.AddControllers()
            .ConfigureApiBehaviorOptions(options =>
            {
                options.SuppressMapClientErrors = true;
                options.InvalidModelStateResponseFactory = ApiErrors.Validation;
            });
        builder.Services.AddOpenApi(options => options.AddDocumentTransformer(ApiDocumentation.ConfigureAsync));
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
        app.UseAuthorization();
        app.MapControllers();
        return app;
    }
}
