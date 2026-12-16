using Application.DTO.Courses;
using Application.DTO.Remarks;
using Application.Enums;
using Application.Exceptions;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Mapping;
using Application.Rules;
using Application.Validation;
using Models.Entities;
using Models.Exceptions;

namespace Application.Services.Remarks;

public sealed class RemarkService(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    ITeamDirectory directory,
    ICycleViews views,
    IAuditTrail audit,
    TimeProvider clock) : IRemarkService
{
    public async Task<RemarkCard> PublishAsync(Guid entryId, PublishRemarkInput input, Guid key, CancellationToken ct)
    {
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
            if (await PreviousAsync(entryId, input, key, ct) is Guid winner)
                return await GetAsync(winner, ct);
            throw;
        }
        return await GetAsync(remark.Id, ct);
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

    public async Task<RemarkCard> GetAsync(Guid remarkId, CancellationToken ct)
    {
        var remark = await unitOfWork.Remarks.GetByIdAsync(remarkId, ct) ?? throw DomainException.NotFound();
        var entry = await unitOfWork.ReviewEntries.FindWithDetailsAsync(remark.ReviewEntryId, ct)
            ?? throw DomainException.NotFound();
        var cycle = entry.Cycle;
        var member = await access.RequireAsync(cycle.CourseId, ct);
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var roles = CycleRules.Roles(cycle, entry, member, roster);
        if (!CycleRules.CanViewEntry(roles, cycle.State, entry.ReviewVersionId))
            throw DomainException.NotFound();

        var current = entry.Remarks.Single(r => r.Id == remarkId);
        return new RemarkCard(entry.ToRemarks().Single(r => r.Id == remarkId), current.Version,
            views.Summary(entry, roster, roles, cycle), cycle.ToRef(), current.WorkVersionId,
            new UserInfo(current.AuthorId, current.Author.DisplayName), current.Justification, current.PublishedAt, []);
    }
}
