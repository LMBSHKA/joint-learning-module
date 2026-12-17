using Application.DTO.Courses;
using Application.DTO.Remarks;
using Application.Enums;
using Application.Exceptions;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Mapping;
using Application.Records;
using Application.Rules;
using Application.Validation;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Remarks;

public sealed class RemarkService(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    IRemarkAccess remarkAccess,
    ITeamDirectory directory,
    ICycleViews views,
    IAuditTrail audit,
    TimeProvider clock) : IRemarkService
{
    public async Task<RemarkCard> PublishAsync(Guid entryId, PublishRemarkInput input, Guid key, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockForEntryAsync(entryId, ct);
        var entry = await unitOfWork.ReviewEntries.FindForReviewAsync(entryId, forUpdate: true, ct)
            ?? throw DomainException.NotFound();
        var cycle = entry.Cycle;
        var member = await access.RequireAsync(cycle.CourseId, ct);
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var roles = CycleRules.Roles(cycle, entry, member, roster);
        if (!CycleRules.CanViewReview(roles, cycle.State, entry.ReviewVersionId))
            throw DomainException.Forbidden();

        if (await PreviousAsync(entryId, input, key, ct) is Guid previous)
            return await GetAsync(previous, ct);

        var now = clock.GetUtcNow();
        CycleRules.AdvanceReview(entry, input.ExpectedVersion, now);
        Validate(cycle, input);
        var remark = new Remark
        {
            CycleId = cycle.Id,
            ReviewEntryId = entryId,
            ReviewerAssignmentId = entry.ActiveAssignment()!.Id,
            WorkVersionId = entry.ReviewVersionId!.Value,
            CriterionId = input.CriterionId,
            AuthorId = member.UserId,
            Problem = input.Problem.Trim(),
            Justification = input.Justification.Trim(),
            PublishedAt = now,
            IdempotencyKey = key,
            ExpectedVersion = input.ExpectedVersion
        };
        unitOfWork.Remarks.Add(remark);
        audit.Record(cycle.CourseId, member.UserId, "remark", remark.Id, "publishRemark",
            new { entryId, remark.ReviewerAssignmentId, remark.WorkVersionId, remark.CriterionId, remark.PublishedAt },
            toState: "new");
        try
        {
            // Publishing and completing both advance the same entry revision.
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception error) when (error is PersistenceException or DomainException { Code: "VERSION_CONFLICT" })
        {
            await transaction.RollbackAsync(ct);
            if (await PreviousAsync(entryId, input, key, ct) is Guid winner)
                return await GetAsync(winner, ct);
            throw;
        }
        var result = await GetAsync(remark.Id, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    private async Task<Guid?> PreviousAsync(Guid entryId, PublishRemarkInput input, Guid key, CancellationToken ct)
    {
        var previous = await unitOfWork.Remarks.FindPublicationAsync(access.Current.Id, key, ct);
        if (previous == null)
            return null;
        if (previous.ReviewEntryId != entryId || previous.ExpectedVersion != input.ExpectedVersion ||
            previous.CriterionId != input.CriterionId || previous.Problem != input.Problem.Trim() ||
            previous.Justification != input.Justification.Trim())
            throw DomainException.IdempotencyConflict();
        return previous.Id;
    }

    private static void Validate(ReviewCycle cycle, PublishRemarkInput input)
    {
        var errors = new Dictionary<string, string[]>();
        if (!cycle.Criteria.Any(c => c.Id == input.CriterionId))
            errors["criterionId"] = ["Выберите критерий этого цикла."];
        if (!InputText.IsValid(input.Problem, 2000))
            errors["problem"] = ["Опишите проблему в пределах 2000 символов."];
        if (!InputText.IsValid(input.Justification, 2000))
            errors["justification"] = ["Укажите обоснование в пределах 2000 символов."];
        if (errors.Count != 0)
            throw DomainException.Invalid(errors);
    }

    public async Task<RemarkCard> ClarifyAsync(Guid remarkId, ClarificationInput input, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockForRemarkAsync(remarkId, ct);
        var context = await remarkAccess.RequireVisibleAsync(remarkId, forUpdate: true, ct);
        var remark = context.Remark;
        var cycle = context.Entry.Cycle;
        if (!RemarkRules.IsAuthor(context, access.Current.Id))
            throw DomainException.Forbidden();
        remark.Advance(input.ExpectedVersion);
        if (!RemarkRules.CanClarify(context))
            throw DomainException.Blocked();
        if (clock.GetUtcNow() >= CycleRules.NextDueAt(cycle))
            throw new DomainException("DEADLINE_EXPIRED", "Срок этапа истёк.");
        if (!InputText.IsValid(input.Text, 2000))
            throw DomainException.Invalid(new() { ["text"] = ["Напишите уточнение в пределах 2000 символов."] });

        audit.Record(cycle.CourseId, access.Current.Id, "remark", remarkId, "clarifyRemark",
            new ClarificationEvent(remark.Version, input.Text.Trim()));
        await unitOfWork.SaveChangesAsync(ct);
        var result = await GetAsync(remarkId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<RemarkCard> WithdrawAsync(Guid remarkId, WithdrawInput input, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockForRemarkAsync(remarkId, ct);
        var (entry, remark, _, _) = await remarkAccess.RequireDecisionAsync(remarkId, AllowedAction.WithdrawRemark,
            input.ExpectedVersion, ct);
        if (!InputText.IsValid(input.Reason, 2000))
            throw DomainException.Invalid(new() { ["reason"] = ["Укажите основание отзыва в пределах 2000 символов."] });

        var teacher = access.Current;
        remark.State = RemarkState.Rejected;
        audit.Record(entry.Cycle.CourseId, teacher.Id, "remark", remarkId, "withdrawRemark",
            new WithdrawalEvent(remark.Version, teacher.DisplayName, remark.Task!.Id),
            reason: input.Reason.Trim(), fromState: "accepted", toState: "rejected");
        await RemarkDecision.SaveAsync(unitOfWork, remarkId, input.ExpectedVersion, ct);
        await transaction.CommitAsync(ct);
        return await GetAsync(remarkId, ct);
    }

    public async Task<RemarkCard> GetAsync(Guid remarkId, CancellationToken ct)
    {
        var context = await remarkAccess.RequireVisibleAsync(remarkId, forUpdate: false, ct);
        var (entry, remark, roster, roles) = context;
        var cycle = entry.Cycle;
        var author = new UserInfo(remark.AuthorId, remark.Author.DisplayName);
        var events = await unitOfWork.Remarks.ListCardEventsAsync(remark, ct);
        var history = RemarkHistory.From(events, author, remark.Version);
        var now = clock.GetUtcNow();
        var hasReadyUpload = roles.Contains(Role.Coordinator) && SubmissionRules.CanSubmit(cycle, entry, entry.Versions.Count > 0)
            && (await unitOfWork.Artifacts.ReadyEntryIdsAsync(cycle.Id, access.Current.Id, ct)).Contains(entry.Id);
        var actions = RemarkRules.Actions(context, access.Current.Id, now);
        var available = actions.Contains(AllowedAction.SubmitAttempt)
            ? AttemptRules.EligibleVersions(context).Select(v => v.ToInfo(entry.ReviewVersionId)).ToArray()
            : [];
        return new RemarkCard(entry.ToRemarks(now).Single(r => r.Id == remarkId), remark.Version,
            views.Summary(entry, roster, roles, cycle, hasReadyUpload), cycle.ToRef(), remark.WorkVersionId,
            author, remark.Justification, remark.PublishedAt, history.Clarifications, history.Dispute, history.Resolution,
            history.Withdrawal, remark.ToTask(now, history.TaskChanges.FirstOrDefault()), history.TaskChanges, available,
            remark.ToAttempts(entry), actions);
    }
}
