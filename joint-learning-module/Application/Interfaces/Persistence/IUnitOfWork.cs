using Application.Interfaces.Repositories;
using Models.Entities;

namespace Application.Interfaces.Persistence;

public interface IUnitOfWork
{
    IUserRepository Users { get; }
    IRepository<Course> Courses { get; }
    ICourseMembershipRepository CourseMemberships { get; }
    ITeamRepository Teams { get; }
    ITeamMembershipRepository TeamMemberships { get; }
    IAssignmentRepository Assignments { get; }
    IReviewCycleRepository ReviewCycles { get; }
    IRepository<ReviewCriterion> ReviewCriteria { get; }
    IReviewEntryRepository ReviewEntries { get; }
    IRepository<ReviewerAssignment> ReviewerAssignments { get; }
    IWorkVersionRepository WorkVersions { get; }
    IRemarkRepository Remarks { get; }
    ICorrectionAttemptRepository CorrectionAttempts { get; }
    IRepository<ReviewException> ReviewExceptions { get; }
    IArtifactRepository Artifacts { get; }
    IAuditRepository AuditLog { get; }

    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct);
    Task<IUnitOfWorkTransaction> BeginReadSnapshotAsync(CancellationToken ct);
    Task SaveChangesAsync(CancellationToken ct);
}
