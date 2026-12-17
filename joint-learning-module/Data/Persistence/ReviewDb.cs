using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Models.Entities;

namespace Data;

public sealed class ReviewDb(DbContextOptions<ReviewDb> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<LocalAccount> LocalAccounts => Set<LocalAccount>();
    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<CourseMembership> CourseMemberships => Set<CourseMembership>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<TeamMembership> TeamMemberships => Set<TeamMembership>();
    public DbSet<Assignment> Assignments => Set<Assignment>();

    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();

    public DbSet<ReviewCycle> ReviewCycles => Set<ReviewCycle>();
    public DbSet<ReviewCriterion> ReviewCriteria => Set<ReviewCriterion>();

    public DbSet<ReviewEntry> ReviewEntries => Set<ReviewEntry>();
    public DbSet<ReviewerAssignment> ReviewerAssignments => Set<ReviewerAssignment>();
    public DbSet<ReviewCompletion> ReviewCompletions => Set<ReviewCompletion>();
    public DbSet<Remark> Remarks => Set<Remark>();
    public DbSet<RemarkTask> RemarkTasks => Set<RemarkTask>();
    public DbSet<CorrectionAttempt> CorrectionAttempts => Set<CorrectionAttempt>();
    public DbSet<ReviewException> ReviewExceptions => Set<ReviewException>();

    public DbSet<WorkVersion> WorkVersions => Set<WorkVersion>();
    public DbSet<Artifact> Artifacts => Set<Artifact>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<User>().HasIndex(x => x.Subject).IsUnique();

        var accounts = model.Entity<LocalAccount>();
        accounts.HasKey(x => x.UserId);
        accounts.HasOne(x => x.User).WithOne().HasForeignKey<LocalAccount>(x => x.UserId);
        accounts.Property(x => x.NormalizedEmail).HasMaxLength(254);
        accounts.HasIndex(x => x.NormalizedEmail).IsUnique();

        var sessions = model.Entity<AuthSession>();
        sessions.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.UserId);
        sessions.Property(x => x.RefreshHash).HasMaxLength(64);
        sessions.HasIndex(x => x.RefreshHash).IsUnique();

        var courses = model.Entity<Course>();
        courses.Property(x => x.WorkingDays).HasColumnType("jsonb");
        courses.Property(x => x.Holidays).HasColumnType("jsonb");
        courses.Property(x => x.Version).IsConcurrencyToken();

        var memberships = model.Entity<CourseMembership>();
        memberships.Property(x => x.Role).HasConversion<string>();
        memberships.Property(x => x.Status).HasConversion<string>();
        memberships.HasIndex(x => new { x.CourseId, x.UserId }).IsUnique().HasFilter("revoked_at IS NULL");
        model.Entity<TeamMembership>().HasIndex(x => new { x.TeamId, x.UserId })
            .IsUnique().HasFilter("left_at IS NULL");
        model.Entity<Assignment>().HasIndex(x => new { x.CourseId, x.DisplayNumber }).IsUnique();

        var audit = model.Entity<AuditEntry>();
        audit.HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId);
        audit.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId);
        audit.Property(x => x.Changes).HasColumnType("jsonb");
        audit.HasIndex(x => new { x.EntityType, x.EntityId, x.CreatedAt });

        var cycles = model.Entity<ReviewCycle>();
        cycles.HasIndex(x => x.AssignmentId).IsUnique();
        cycles.HasOne(x => x.Assignment).WithMany().HasForeignKey(x => new { x.AssignmentId, x.CourseId })
            .HasPrincipalKey(x => new { x.Id, x.CourseId });
        cycles.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy);
        cycles.HasMany(x => x.Criteria).WithOne().HasForeignKey(x => x.CycleId);
        cycles.Property(x => x.State).HasConversion<string>();
        cycles.Property(x => x.Version).IsConcurrencyToken();

        var criteria = model.Entity<ReviewCriterion>();
        criteria.HasIndex(x => new { x.CycleId, x.Position }).IsUnique();
        criteria.Property(x => x.Title).HasMaxLength(200);
        criteria.ToTable(t => t.HasCheckConstraint("ck_criterion_position", "position BETWEEN 1 AND 5"));

        var entries = model.Entity<ReviewEntry>();
        entries.HasIndex(x => new { x.CycleId, x.TeamId }).IsUnique();
        entries.Property(x => x.Version).IsConcurrencyToken();
        entries.HasMany(x => x.Assignments).WithOne().HasForeignKey(x => x.ReviewEntryId);

        entries.HasMany(e => e.Versions).WithOne().HasForeignKey(v => v.ReviewEntryId);
        entries.HasOne<WorkVersion>().WithMany()
            .HasForeignKey(e => new { e.ReviewVersionId, e.Id })
            .HasPrincipalKey(v => new { v.Id, v.ReviewEntryId });

        var versions = model.Entity<WorkVersion>();
        versions.HasIndex(v => new { v.ReviewEntryId, v.Number }).IsUnique();
        versions.HasIndex(v => new { v.AuthorId, v.IdempotencyKey }).IsUnique();
        versions.HasOne(v => v.Artifact).WithMany()
            .HasForeignKey(v => new { v.ArtifactId, v.ReviewEntryId })
            .HasPrincipalKey(a => new { a.Id, a.ReviewEntryId });
        versions.ToTable(t => t.HasCheckConstraint("ck_work_version_number", "number > 0"));

        var reviewers = model.Entity<ReviewerAssignment>();
        reviewers.HasIndex(x => x.ReviewEntryId).HasFilter("ended_at IS NULL").IsUnique();
        reviewers.Property(x => x.Reason).HasMaxLength(2000);

        var completions = model.Entity<ReviewCompletion>();
        completions.HasOne<ReviewerAssignment>().WithOne(a => a.Completion)
            .HasForeignKey<ReviewCompletion>(x => new { x.ReviewerAssignmentId, x.ReviewEntryId })
            .HasPrincipalKey<ReviewerAssignment>(a => new { a.Id, a.ReviewEntryId });
        completions.HasOne<WorkVersion>().WithMany()
            .HasForeignKey(x => new { x.WorkVersionId, x.ReviewEntryId })
            .HasPrincipalKey(v => new { v.Id, v.ReviewEntryId });

        var remarks = model.Entity<Remark>();
        remarks.Property(r => r.State).HasConversion<string>();
        remarks.Property(r => r.Version).IsConcurrencyToken();
        remarks.HasIndex(r => new { r.AuthorId, r.IdempotencyKey }).IsUnique();
        remarks.HasOne<ReviewEntry>().WithMany(e => e.Remarks)
            .HasForeignKey(r => new { r.ReviewEntryId, r.CycleId })
            .HasPrincipalKey(e => new { e.Id, e.CycleId });
        remarks.HasOne(r => r.Criterion).WithMany()
            .HasForeignKey(r => new { r.CriterionId, r.CycleId })
            .HasPrincipalKey(c => new { c.Id, c.CycleId });
        remarks.HasOne<ReviewerAssignment>().WithMany()
            .HasForeignKey(r => new { r.ReviewerAssignmentId, r.ReviewEntryId })
            .HasPrincipalKey(a => new { a.Id, a.ReviewEntryId });
        remarks.HasOne<WorkVersion>().WithMany()
            .HasForeignKey(r => new { r.WorkVersionId, r.ReviewEntryId })
            .HasPrincipalKey(v => new { v.Id, v.ReviewEntryId });

        var tasks = model.Entity<RemarkTask>();
        tasks.HasOne<Remark>().WithOne(r => r.Task).HasForeignKey<RemarkTask>(t => t.RemarkId);
        tasks.HasOne<User>().WithMany().HasForeignKey(t => t.CreatedBy);

        var attempts = model.Entity<CorrectionAttempt>();
        attempts.Property(a => a.State).HasConversion<string>();
        attempts.HasIndex(a => a.RemarkId).IsUnique().HasFilter("state = 'Pending'");
        attempts.HasIndex(a => new { a.AuthorId, a.IdempotencyKey }).IsUnique();
        attempts.HasOne<Remark>().WithMany(r => r.Attempts)
            .HasForeignKey(a => new { a.RemarkId, a.ReviewEntryId })
            .HasPrincipalKey(r => new { r.Id, r.ReviewEntryId });
        attempts.HasOne<WorkVersion>().WithMany()
            .HasForeignKey(a => new { a.WorkVersionId, a.ReviewEntryId })
            .HasPrincipalKey(v => new { v.Id, v.ReviewEntryId });
        attempts.HasOne(a => a.ReviewerAssignment).WithMany()
            .HasForeignKey(a => new { a.ReviewerAssignmentId, a.ReviewEntryId })
            .HasPrincipalKey(r => new { r.Id, r.ReviewEntryId });

        var exceptions = model.Entity<ReviewException>();
        exceptions.Property(x => x.TargetType).HasConversion<string>();
        exceptions.Property(x => x.Reason).HasMaxLength(2000);
        exceptions.HasIndex(x => new { x.CycleId, x.TargetType, x.TargetId }).IsUnique();
        exceptions.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy);
        exceptions.HasOne<ReviewEntry>().WithMany(e => e.Exceptions)
            .HasForeignKey(x => new { x.ReviewEntryId, x.CycleId })
            .HasPrincipalKey(e => new { e.Id, e.CycleId });
        exceptions.HasOne<Remark>().WithMany()
            .HasForeignKey(x => new { x.RemarkId, x.ReviewEntryId })
            .HasPrincipalKey(r => new { r.Id, r.ReviewEntryId });
        exceptions.ToTable(t => t.HasCheckConstraint("ck_review_exception_target",
            "(target_type IN ('Work', 'Review') AND target_id = review_entry_id AND remark_id IS NULL) OR " +
            "(target_type = 'Remark' AND remark_id IS NOT NULL AND target_id = remark_id)"));

        var artifacts = model.Entity<Artifact>();
        artifacts.HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId);
        artifacts.HasOne<User>().WithMany().HasForeignKey(x => x.OwnerId);
        artifacts.HasOne<ReviewEntry>().WithMany().HasForeignKey(x => x.ReviewEntryId);
        artifacts.Property(x => x.Version).IsConcurrencyToken();
        artifacts.Property(x => x.State).HasConversion<string>();
        artifacts.HasIndex(x => x.ObjectKey).IsUnique();
        artifacts.ToTable(t => t.HasCheckConstraint("ck_artifact_size", $"size_bytes BETWEEN 1 AND {Artifact.MaxSize}"));

        foreach (var entity in model.Model.GetEntityTypes())
        {
            entity.SetTableName(JsonNamingPolicy.SnakeCaseLower.ConvertName(entity.GetTableName()!));
            foreach (var property in entity.GetProperties())
                property.SetColumnName(JsonNamingPolicy.SnakeCaseLower.ConvertName(property.Name));
            foreach (var key in entity.GetForeignKeys())
                key.DeleteBehavior = DeleteBehavior.Restrict;
        }
    }
}
