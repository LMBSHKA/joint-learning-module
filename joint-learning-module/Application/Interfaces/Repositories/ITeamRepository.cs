using Application.DTO.Teams;
using Models.Entities;

namespace Application.Interfaces.Repositories;

public interface ITeamRepository : IRepository<Team>
{
    Task<TeamInfo[]> ListForCourseAsync(Guid courseId, Guid? memberId, CancellationToken ct);
}
