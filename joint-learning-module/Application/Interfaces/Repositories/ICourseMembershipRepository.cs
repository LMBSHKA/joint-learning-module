using Models.Entities;

namespace Application.Interfaces.Repositories;

public interface ICourseMembershipRepository : IRepository<CourseMembership>
{
    Task<CourseMembership?> FindActiveAsync(Guid userId, Guid courseId, CancellationToken ct);
    Task<CourseMembership[]> ListActiveForUserAsync(Guid userId, CancellationToken ct);
}
