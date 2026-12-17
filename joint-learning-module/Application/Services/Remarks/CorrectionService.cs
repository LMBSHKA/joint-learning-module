using Application.DTO.Remarks;
using Application.Exceptions;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Mapping;
using Application.Rules;
using Application.Validation;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Remarks;

public sealed class CorrectionService(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    IRemarkAccess remarkAccess,
    IRemarkService remarks,
    IAuditTrail audit,
    TimeProvider clock) : ICorrectionService
{
    public async Task<SubmittedAttempt> SubmitAsync(Guid remarkId, SubmitAttemptInput input, Guid key, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockForRemarkAsync(remarkId, ct);
        var context = await remarkAccess.RequireVisibleAsync(remarkId, forUpdate: true, ct);
        var actorId = access.Current.Id;
        if (!AttemptRules.IsAssignee(context, actorId))
            throw DomainException.Forbidden();
        if (await PreviousAsync(remarkId, key, input, ct) is { } previous)
            return previous;

        var remark = context.Remark;
        remark.Advance(input.ExpectedVersion);
        if (!RemarkRules.CanManageTask(context))
            throw DomainException.Blocked();
        var now = clock.GetUtcNow();
        if (AttemptRules.Expired(context, now))
            throw new DomainException("DEADLINE_EXPIRED", "Срок задачи или этапа доработки истёк.");
        var errors = new Dictionary<string, string[]>();
        if (!AttemptRules.EligibleVersions(context).Any(v => v.Id == input.WorkVersionId))
            errors["workVersionId"] = ["Выберите сданную версию этой работы новее исходной."];
        if (!InputText.IsValid(input.Location, 2000))
            errors["location"] = ["Укажите место исправления в пределах 2000 символов."];
        if (errors.Count != 0)
            throw DomainException.Invalid(errors);

        var attempt = new CorrectionAttempt
        {
            RemarkId = remarkId,
            ReviewEntryId = context.Entry.Id,
            WorkVersionId = input.WorkVersionId,
            AuthorId = actorId,
            Location = input.Location.Trim(),
            SubmittedAt = now,
            IdempotencyKey = key,
            ExpectedVersion = input.ExpectedVersion
        };
        unitOfWork.CorrectionAttempts.Add(attempt);
        remark.State = RemarkState.InReview;
        audit.Record(context.Entry.Cycle.CourseId, actorId, "remark", remarkId, "submitAttempt",
            new { attemptId = attempt.Id, attempt.WorkVersionId, attempt.SubmittedAt, remark.Version },
            fromState: "accepted", toState: "inReview");
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (Exception error) when (error is PersistenceException or DomainException { Code: "VERSION_CONFLICT" })
        {
            await transaction.RollbackAsync(ct);
            if (await PreviousAsync(remarkId, key, input, ct) is { } winner)
                return winner;
            var current = await unitOfWork.Remarks.GetByIdAsync(remarkId, ct);
            if (current != null && current.Version != input.ExpectedVersion)
                throw DomainException.Conflict(current.Version);
            throw;
        }
        // Use the database timestamp precision for the original response and all retries.
        var saved = await unitOfWork.CorrectionAttempts.GetByIdAsync(attempt.Id, ct) ?? throw DomainException.NotFound();
        return saved.ToSubmission();
    }

    public Task<RemarkCard> ConfirmAsync(Guid remarkId, Guid attemptId, ConfirmAttemptInput input, CancellationToken ct) =>
        DecideAsync(remarkId, attemptId, input.ExpectedVersion, AttemptState.Confirmed, null, ct);

    public Task<RemarkCard> ReturnAsync(Guid remarkId, Guid attemptId, ReturnAttemptInput input, CancellationToken ct) =>
        DecideAsync(remarkId, attemptId, input.ExpectedVersion, AttemptState.Returned, input.Reason, ct);

    private async Task<RemarkCard> DecideAsync(Guid remarkId, Guid attemptId, int expectedVersion,
        AttemptState decision, string? reason,
        CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockForRemarkAsync(remarkId, ct);
        var context = await remarkAccess.RequireVisibleAsync(remarkId, forUpdate: true, ct);
        var remark = context.Remark;
        var attempt = remark.Attempts.SingleOrDefault(a => a.Id == attemptId) ?? throw DomainException.NotFound();
        var actorId = access.Current.Id;
        if (!AttemptRules.IsIndependentReviewer(context, attempt, actorId))
            throw DomainException.Forbidden();
        remark.Advance(expectedVersion);
        if (!AttemptRules.CanDecide(context, attempt))
            throw DomainException.Blocked();
        var now = clock.GetUtcNow();
        if (now >= context.Entry.Cycle.ReworkDueAt)
            throw new DomainException("DEADLINE_EXPIRED", "Срок доработки истёк.");

        var returned = decision == AttemptState.Returned;
        if (returned && !InputText.IsValid(reason, 2000))
            throw DomainException.Invalid(new() { ["reason"] = ["Укажите причину возврата в пределах 2000 символов."] });

        attempt.ReviewerAssignmentId = context.Entry.ActiveAssignment()!.Id;
        attempt.DecidedAt = now;
        attempt.State = decision;
        attempt.ReturnReason = reason?.Trim();
        remark.State = returned ? RemarkState.Accepted : RemarkState.Confirmed;
        audit.Record(context.Entry.Cycle.CourseId, actorId, "remark", remarkId,
            returned ? "returnAttempt" : "confirmAttempt",
            new { attemptId, attempt.WorkVersionId, attempt.ReviewerAssignmentId, attempt.DecidedAt, remark.Version },
            reason: attempt.ReturnReason, fromState: "inReview", toState: returned ? "accepted" : "confirmed");
        await unitOfWork.SaveChangesAsync(ct);
        var result = await remarks.GetAsync(remarkId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    private async Task<SubmittedAttempt?> PreviousAsync(Guid remarkId, Guid key, SubmitAttemptInput input,
        CancellationToken ct)
    {
        var previous = await unitOfWork.CorrectionAttempts.FindSubmissionAsync(access.Current.Id, key, ct);
        if (previous == null)
            return null;
        if (previous.RemarkId != remarkId || previous.ExpectedVersion != input.ExpectedVersion ||
            previous.WorkVersionId != input.WorkVersionId || previous.Location != input.Location.Trim())
            throw DomainException.IdempotencyConflict();
        return previous.ToSubmission();
    }
}
