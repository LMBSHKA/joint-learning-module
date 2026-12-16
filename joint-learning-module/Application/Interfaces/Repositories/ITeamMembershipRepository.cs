using Application.Records;
using Models.Entities;

namespace Application.Interfaces.Repositories;

public interface ITeamMembershipRepository : IRepository<TeamMembership>
{
    Task<bool> IsActiveAsync(Guid userId, Guid teamId, Guid courseId, CancellationToken ct);
    Task<UserTeam[]> ListActiveForUserAsync(Guid userId, CancellationToken ct);
    Task<TeamMember[]> ListActiveForCourseAsync(Guid courseId, CancellationToken ct);
}
