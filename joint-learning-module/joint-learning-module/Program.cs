using Scalar.AspNetCore;

namespace Review.Api;

public static class Program
{
    public static void Main(string[] args) => Build(CreateBuilder(args)).Run();

    public static WebApplicationBuilder CreateBuilder(string[] args)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ApplicationName = typeof(Program).Assembly.GetName().Name
        });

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
