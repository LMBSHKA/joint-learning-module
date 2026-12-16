using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;

namespace Data.Repositories;

internal sealed class UserRepository(ReviewDb db) : Repository<User>(db), IUserRepository
{
    public Task<User?> FindActiveBySubjectAsync(string subject, CancellationToken ct) =>
        ReadOnly.SingleOrDefaultAsync(u => u.Subject == subject && u.Active, ct);
}
