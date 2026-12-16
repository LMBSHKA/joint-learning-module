using System.Text.Json;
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

    private sealed record ClarificationEvent(int Version, string Text);

    public async Task<RemarkCard> ClarifyAsync(Guid remarkId, ClarificationInput input, CancellationToken ct)
    {
        var context = await RequireVisibleAsync(remarkId, forUpdate: true, ct);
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
        return await GetAsync(remarkId, ct);
    }

    private async Task<VisibleRemark> RequireVisibleAsync(Guid remarkId, bool forUpdate, CancellationToken ct)
    {
        var entry = await unitOfWork.ReviewEntries.FindForRemarkAsync(remarkId, forUpdate, ct)
            ?? throw DomainException.NotFound();
        var cycle = entry.Cycle;
        var member = await access.RequireAsync(cycle.CourseId, ct);
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var roles = CycleRules.Roles(cycle, entry, member, roster);
        if (!CycleRules.CanViewEntry(roles, cycle.State, entry.ReviewVersionId))
            throw DomainException.NotFound();

        return new VisibleRemark(entry, entry.Remarks.Single(r => r.Id == remarkId), roster, roles);
    }

    public async Task<RemarkCard> GetAsync(Guid remarkId, CancellationToken ct)
    {
        var context = await RequireVisibleAsync(remarkId, forUpdate: false, ct);
        var (entry, remark, roster, roles) = context;
        var cycle = entry.Cycle;
        var author = new UserInfo(remark.AuthorId, remark.Author.DisplayName);
        var history = await unitOfWork.Remarks.ListClarificationsAsync(remark, ct);
        var clarifications = history.OrderBy(a => a.CreatedAt).ThenBy(a => a.Id)
            .Select(a => (Event: a, Data: JsonSerializer.Deserialize<ClarificationEvent>(a.Changes, JsonSerializerOptions.Web)!))
            .Where(item => item.Data.Version <= remark.Version)
            .Select(item => new Clarification(item.Event.Id, author, item.Data.Text, item.Event.CreatedAt)).ToArray();
        var canClarify = RemarkRules.IsAuthor(context, access.Current.Id) && RemarkRules.CanClarify(context)
            && clock.GetUtcNow() < CycleRules.NextDueAt(cycle);
        return new RemarkCard(entry.ToRemarks().Single(r => r.Id == remarkId), remark.Version,
            views.Summary(entry, roster, roles, cycle), cycle.ToRef(), remark.WorkVersionId,
            author, remark.Justification, remark.PublishedAt, clarifications,
            canClarify ? [AllowedAction.ClarifyRemark] : []);
    }
}
