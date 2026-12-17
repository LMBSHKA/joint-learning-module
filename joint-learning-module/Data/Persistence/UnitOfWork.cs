using System.Data;
using Application.Exceptions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Repositories;
using Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Models.Entities;
using Models.Exceptions;
using Models.Interfaces;

namespace Data.Persistence;

public sealed class UnitOfWork(ReviewDb db) : IUnitOfWork
{
    public IUserRepository Users { get; } = new UserRepository(db);
    public IRepository<Course> Courses { get; } = new Repository<Course>(db);
    public ICourseMembershipRepository CourseMemberships { get; } = new CourseMembershipRepository(db);
    public ITeamRepository Teams { get; } = new TeamRepository(db);
    public ITeamMembershipRepository TeamMemberships { get; } = new TeamMembershipRepository(db);
    public IAssignmentRepository Assignments { get; } = new AssignmentRepository(db);
    public IReviewCycleRepository ReviewCycles { get; } = new ReviewCycleRepository(db);
    public IRepository<ReviewCriterion> ReviewCriteria { get; } = new Repository<ReviewCriterion>(db);
    public IReviewEntryRepository ReviewEntries { get; } = new ReviewEntryRepository(db);
    public IRepository<ReviewerAssignment> ReviewerAssignments { get; } = new Repository<ReviewerAssignment>(db);
    public IWorkVersionRepository WorkVersions { get; } = new WorkVersionRepository(db);
    public IRemarkRepository Remarks { get; } = new RemarkRepository(db);
    public ICorrectionAttemptRepository CorrectionAttempts { get; } = new CorrectionAttemptRepository(db);
    public IRepository<ReviewException> ReviewExceptions { get; } = new Repository<ReviewException>(db);
    public IArtifactRepository Artifacts { get; } = new ArtifactRepository(db);
    public IAuditRepository AuditLog { get; } = new AuditRepository(db);

    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct) =>
        new UnitOfWorkTransaction(await db.Database.BeginTransactionAsync(ct));

    public async Task<IUnitOfWorkTransaction> BeginReadSnapshotAsync(CancellationToken ct)
    {
        var isolation = db.Database.IsNpgsql() ? IsolationLevel.RepeatableRead : IsolationLevel.Serializable;
        return new UnitOfWorkTransaction(await db.Database.BeginTransactionAsync(isolation, ct));
    }

    public async Task SaveChangesAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException conflict)
        {
            var entry = conflict.Entries.First();
            var values = await entry.GetDatabaseValuesAsync(ct) ?? throw DomainException.NotFound();
            throw DomainException.Conflict(values.GetValue<int>(nameof(IVersioned.Version)));
        }
        catch (DbUpdateException error)
        {
            throw new PersistenceException(error);
        }
    }
}
