using Application.DTO.Courses;
using Models.Entities;

namespace Application.Interfaces.Repositories;

public interface IAssignmentRepository : IRepository<Assignment>
{
    Task<AssignmentRef[]> ListAvailableAsync(Guid courseId, CancellationToken ct);
}
