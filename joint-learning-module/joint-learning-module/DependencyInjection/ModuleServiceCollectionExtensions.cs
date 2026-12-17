using Application.Interfaces.Persistence;
using Application.Interfaces.Repositories;
using Application.Interfaces.Services;
using Application.Interfaces.Storage;
using Application.Services.Artifacts;
using Application.Services.Audit;
using Application.Services.Auth;
using Application.Services.Courses;
using Application.Services.Cycles;
using Application.Services.Entries;
using Application.Services.Remarks;
using Application.Services.Teams;
using Data;
using Data.Persistence;
using Data.Repositories;
using Data.Storage;
using Microsoft.EntityFrameworkCore;

namespace Review.Api.DependencyInjection;

internal static class ModuleServiceCollectionExtensions
{
    internal static IServiceCollection AddReviewModule(this IServiceCollection services,
        IConfiguration configuration, string contentRootPath)
    {
        services.AddDbContext<ReviewDb>(options => options.UseNpgsql(configuration.GetConnectionString("Review")));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPdfStore>(new PdfStore(Path.Combine(contentRootPath, "App_Data", "artifacts")));

        services.AddSingleton<IPdfInspector>(provider => new PdfInspector(
            provider.GetRequiredService<IPdfStore>(), configuration["PdfCheck:Executable"] ?? "pdftoppm"));

        services.AddScoped<ICourseAccessService, CourseAccessService>();
        services.AddScoped<ICourseService, CourseService>();
        services.AddScoped<IAuditTrail, AuditTrail>();
        services.AddScoped<ICycleEvents, CycleEvents>();
        services.AddScoped<IDraftEditor, DraftEditor>();
        services.AddScoped<IDraftService, DraftService>();
        services.AddScoped<ITeamDirectory, TeamDirectory>();
        services.AddScoped<ICycleViews, CycleViews>();
        services.AddScoped<ICycleQueries, CycleQueries>();
        services.AddScoped<IAssignmentService, AssignmentService>();
        services.AddScoped<ITransitionService, TransitionService>();
        services.AddScoped<IDeadlineService, DeadlineService>();
        services.AddScoped<IReviewExceptionService, ReviewExceptionService>();
        services.AddScoped<IEntryService, EntryService>();
        services.AddScoped<IReviewService, ReviewService>();
        services.AddScoped<IRemarkService, RemarkService>();
        services.AddScoped<IRemarkAccess, RemarkAccess>();
        services.AddScoped<IRemarkTaskService, RemarkTaskService>();
        services.AddScoped<IDisputeService, DisputeService>();
        services.AddScoped<ICorrectionService, CorrectionService>();
        services.AddScoped<IArtifactService, ArtifactService>();
        return services;
    }
}
