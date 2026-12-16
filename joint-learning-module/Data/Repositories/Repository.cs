using Application.Interfaces.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Interfaces;

namespace Data.Repositories;

internal class Repository<TEntity>(ReviewDb db) : IRepository<TEntity> where TEntity : class, IEntity
{
    protected ReviewDb Db { get; } = db;
    protected DbSet<TEntity> Entities => Db.Set<TEntity>();
    protected IQueryable<TEntity> ReadOnly => Entities.AsNoTracking();

    public Task<TEntity?> GetByIdAsync(Guid id, CancellationToken ct) =>
        ReadOnly.SingleOrDefaultAsync(entity => entity.Id == id, ct);

    public ValueTask<TEntity?> FindForUpdateAsync(Guid id, CancellationToken ct) =>
        Entities.FindAsync([id], ct);

    public void Add(TEntity entity) => Entities.Add(entity);
    public void AddRange(IEnumerable<TEntity> entities) => Entities.AddRange(entities);
    public void Remove(TEntity entity) => Entities.Remove(entity);
    public void RemoveRange(IEnumerable<TEntity> entities) => Entities.RemoveRange(entities);
}
