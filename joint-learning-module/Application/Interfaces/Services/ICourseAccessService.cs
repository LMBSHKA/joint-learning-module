using Models.Entities;

namespace Application.Interfaces.Services;

public interface ICourseAccessService
{
    User Current { get; }

    Task<bool> AuthenticateAsync(string subject, CancellationToken ct);
    Task<CourseMembership> RequireAsync(Guid courseId, CancellationToken ct);
    Task<CourseMembership> RequireTeacherAsync(Guid courseId, CancellationToken ct);
}
