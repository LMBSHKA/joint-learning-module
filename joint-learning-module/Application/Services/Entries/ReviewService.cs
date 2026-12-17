using Application.DTO.Entries;
using Application.Exceptions;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Mapping;
using Application.Records;
using Application.Rules;
using Models.Entities;
using Models.Exceptions;

namespace Application.Services.Entries;

public sealed class ReviewService(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    ITeamDirectory directory,
    ICycleViews views,
    IAuditTrail audit,
    TimeProvider clock) : IReviewService
{
    public async Task<Review> GetAsync(Guid entryId, CancellationToken ct) =>
        Describe(await RequireReviewerAsync(entryId, forUpdate: false, ct));

    public async Task<Review> CompleteAsync(Guid entryId, CompleteReviewInput input, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockForEntryAsync(entryId, ct);
        var visible = await RequireReviewerAsync(entryId, forUpdate: true, ct);
        var entry = visible.Entry;
        var cycle = entry.Cycle;
        var now = clock.GetUtcNow();
        CycleRules.AdvanceReview(entry, input.ExpectedVersion, now);
        var noRemarks = entry.Remarks.Count == 0;
        if (input.NoRemarks.HasValue && input.NoRemarks != noRemarks)
            throw DomainException.Invalid(new() { ["noRemarks"] = ["Признак не соответствует числу замечаний."] });

        var assignment = entry.ActiveAssignment()!;
        var completion = new ReviewCompletion
        {
            ReviewerAssignmentId = assignment.Id,
            ReviewEntryId = entry.Id,
            WorkVersionId = entry.ReviewVersionId!.Value,
            NoRemarks = noRemarks,
            RemarkCount = entry.Remarks.Count,
            CompletedAt = now.ToMicrosecondPrecision()
        };
        assignment.Completion = completion;
        audit.Record(cycle.CourseId, access.Current.Id, "entry", entry.Id, "completeReview",
            new { completion.ReviewerAssignmentId, completion.WorkVersionId, completion.NoRemarks,
                completion.RemarkCount, completion.CompletedAt },
            fromState: "open", toState: noRemarks ? "completedWithoutRemarks" : "completed");
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (PersistenceException)
        {
            // The unique constraint may fire before EF checks the entry revision.
            var current = await unitOfWork.ReviewEntries.GetByIdAsync(entryId, ct);
            if (current != null && current.Version != input.ExpectedVersion)
                throw DomainException.Conflict(current.Version);
            throw;
        }
        await transaction.CommitAsync(ct);
        return Describe(visible);
    }

    private async Task<VisibleEntry> RequireReviewerAsync(Guid entryId, bool forUpdate, CancellationToken ct)
    {
        var entry = await unitOfWork.ReviewEntries.FindForReviewAsync(entryId, forUpdate, ct)
            ?? throw DomainException.NotFound();
        var cycle = entry.Cycle;
        var member = await access.RequireAsync(cycle.CourseId, ct);
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var roles = CycleRules.Roles(cycle, entry, member, roster);
        if (!CycleRules.CanViewReview(roles, cycle.State, entry.ReviewVersionId))
            throw forUpdate ? DomainException.Forbidden() : DomainException.NotFound();
        return new VisibleEntry(entry, roster, roles);
    }

    private Review Describe(VisibleEntry visible)
    {
        var (entry, roster, roles) = visible;
        var cycle = entry.Cycle;
        var version = entry.Versions.Single(v => v.Id == entry.ReviewVersionId);
        var completion = entry.CurrentCompletion();
        return new Review(views.Summary(entry, roster, roles, cycle), cycle.ToRef(), cycle.ToDeadlines(),
            cycle.ToCriteria(), version.ToInfo(entry.ReviewVersionId), entry.ToRemarks(clock.GetUtcNow()),
            completion?.CompletedAt, completion?.NoRemarks);
    }
}
