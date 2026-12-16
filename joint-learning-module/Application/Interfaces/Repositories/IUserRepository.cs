using Models.Entities;

namespace Application.Interfaces.Repositories;

public interface IUserRepository : IRepository<User>
{
    Task<User?> FindActiveBySubjectAsync(string subject, CancellationToken ct);
}
