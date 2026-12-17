using Application.DTO.Courses;
using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;

namespace Data.Repositories;

internal sealed class UserRepository(ReviewDb db) : Repository<User>(db), IUserRepository
{
    public Task<User?> FindActiveBySubjectAsync(string subject, CancellationToken ct) =>
        ReadOnly.SingleOrDefaultAsync(u => u.Subject == subject && u.Active, ct);

    public Task<Dictionary<Guid, UserInfo>> ListInfoAsync(Guid[] ids, CancellationToken ct) =>
        ReadOnly.Where(u => ids.Contains(u.Id)).Select(u => new UserInfo(u.Id, u.DisplayName))
            .ToDictionaryAsync(u => u.Id, ct);
}
