using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Courses;

public sealed class CourseAccessService(IUnitOfWork unitOfWork) : ICourseAccessService
{
    private User? current;

    public User Current => current ?? throw DomainException.SessionExpired();

    public async Task<bool> AuthenticateAsync(string subject, CancellationToken ct)
    {
        current = await unitOfWork.Users.FindActiveBySubjectAsync(subject, ct);
        return current != null;
    }

    public async Task<CourseMembership> RequireAsync(Guid courseId, CancellationToken ct) =>
        await unitOfWork.CourseMemberships.FindActiveAsync(Current.Id, courseId, ct)
            ?? throw DomainException.NotFound();

    public async Task<CourseMembership> RequireTeacherAsync(Guid courseId, CancellationToken ct)
    {
        var member = await RequireAsync(courseId, ct);
        return member.Role == CourseRole.Teacher ? member : throw DomainException.Forbidden();
    }
}
