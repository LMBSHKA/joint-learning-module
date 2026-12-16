using Application.DTO.Courses;

namespace Application.Interfaces.Services;

public interface ICourseService
{
    Task<Me> GetMeAsync(CancellationToken ct);
    Task<AssignmentCard> GetAssignmentAsync(Guid assignmentId, CancellationToken ct);
}
