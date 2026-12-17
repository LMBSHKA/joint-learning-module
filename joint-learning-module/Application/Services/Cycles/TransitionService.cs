using System.Text.Json;
using Application.DTO.Cycles;
using Application.Enums;
using Application.Exceptions;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Interfaces.Storage;
using Application.Mapping;
using Application.Rules;
using Application.Validation;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Cycles;

public sealed class TransitionService(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    ITeamDirectory directory,
    ICycleViews views,
    IAuditTrail audit,
    IPdfStore store,
    TimeProvider clock) : ITransitionService
{
    public async Task<Readiness> CheckAsync(Guid cycleId, Transition action, CancellationToken ct)
    {
        var cycle = await unitOfWork.ReviewCycles.FindWithDetailsAsync(cycleId, ct)
            ?? throw DomainException.NotFound();
        await access.RequireTeacherAsync(cycle.CourseId, ct);
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var entries = await unitOfWork.ReviewEntries.ListForCycleAsync(cycleId, ct);
        var (issues, next) = action switch
        {
            Transition.Start => (CycleReadiness.Inspect(cycle, entries, roster, clock.GetUtcNow()).ToArray(),
                AllowedAction.Start),
            Transition.OpenReview => (await ReviewReadiness.InspectAsync(cycle, entries, roster, store, ct),
                AllowedAction.OpenReview),
            Transition.OpenRework or Transition.Close or Transition.CloseWithExceptions =>
                (await CompletionReadiness.InspectAsync(cycle, entries, action, store, ct),
                    action switch
                    {
                        Transition.OpenRework => AllowedAction.OpenRework,
                        Transition.CloseWithExceptions => AllowedAction.CloseWithExceptions,
                        _ => AllowedAction.Close
                    }),
            _ => throw DomainException.Invalid(new() { ["action"] = ["Укажите доступный переход."] })
        };
        AllowedAction[] actions = issues.Length == 0 ? [next] : [];
        if (issues.Any(i => i.Code is "MISSING_WORK" or "MISSING_REVIEW" &&
            entries.Any(e => e.Id == i.TargetId && CycleRules.MissingTarget(cycle, e) == i.TargetType)))
            actions = [AllowedAction.AddException];
        if (action == Transition.Close && issues.Length != 0 &&
            issues.All(i => i.Code is "EXCEPTIONS_EXIST" or "OPEN_REMARK"))
            actions = [AllowedAction.CloseWithExceptions];
        var open = action is Transition.Close or Transition.CloseWithExceptions ? entries.ToOpenRemarks() : [];
        return new Readiness(cycle.ToRef(), action, issues.Length == 0, issues, entries.ToCounts(),
            entries.ToExceptions(), open, actions);
    }

    public async Task<Cycle> StartAsync(Guid cycleId, StartInput input, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        var cycle = await unitOfWork.ReviewCycles.FindWithDetailsForUpdateAsync(cycleId, ct)
            ?? throw DomainException.NotFound();
        var teacher = await access.RequireTeacherAsync(cycle.CourseId, ct);
        cycle.Advance(input.ExpectedVersion);

        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var entries = await unitOfWork.ReviewEntries.ListForCycleAsync(cycleId, ct);
        var blockers = CycleReadiness.Inspect(cycle, entries, roster, clock.GetUtcNow()).ToArray();
        if (blockers.Length != 0)
            throw new TransitionBlockedException(blockers);

        cycle.State = CycleState.Submission;
        audit.Record(cycle.CourseId, teacher.UserId, "cycle", cycle.Id, "start",
            new { cycle.Version, teams = entries.Length }, fromState: "draft", toState: "submission");
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        var summaries = entries.Select(e => views.Summary(e, roster, [Role.Teacher], cycle)).ToArray();
        return await views.OverviewAsync(cycle, summaries, teacher, entries.ToCounts(), ct);
    }

    public Task<Cycle> OpenReworkAsync(Guid cycleId, OpenReworkInput input, CancellationToken ct) =>
        AdvanceAfterReviewsAsync(cycleId, input.ExpectedVersion, Transition.OpenRework, [], ct);

    public Task<Cycle> CloseAsync(Guid cycleId, CloseInput input, CancellationToken ct) =>
        AdvanceAfterReviewsAsync(cycleId, input.ExpectedVersion, Transition.Close, [], ct);

    public Task<Cycle> CloseWithExceptionsAsync(Guid cycleId, CloseWithExceptionsInput input, CancellationToken ct) =>
        AdvanceAfterReviewsAsync(cycleId, input.ExpectedVersion, Transition.CloseWithExceptions, input.Exceptions, ct);

    public async Task<Cycle> CancelAsync(Guid cycleId, CancelInput input, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockAsync(cycleId, ct);
        var cycle = await unitOfWork.ReviewCycles.FindWithDetailsForUpdateAsync(cycleId, ct)
            ?? throw DomainException.NotFound();
        var teacher = await access.RequireTeacherAsync(cycle.CourseId, ct);
        cycle.Advance(input.ExpectedVersion);
        if (!CycleRules.IsActive(cycle))
            throw DomainException.Blocked();
        if (!InputText.IsValid(input.Reason, 2000))
            throw DomainException.Invalid(new() { ["reason"] = ["Укажите причину отмены в пределах 2000 символов."] });

        var reason = input.Reason.Trim();
        var previous = JsonNamingPolicy.CamelCase.ConvertName(cycle.State.ToString());
        var entries = await unitOfWork.ReviewEntries.ListForUpdateAsync(cycleId, ct);
        cycle.State = CycleState.Cancelled;
        cycle.ClosedAt = clock.GetUtcNow().ToMicrosecondPrecision();
        ExcludeOpenRemarks(cycle, entries, _ => reason);
        audit.Record(cycle.CourseId, teacher.UserId, "cycle", cycle.Id, "cancel",
            new { cycle.Version, cycle.ClosedAt }, reason: reason, fromState: previous, toState: "cancelled");
        return await SaveTransitionAsync(cycle, entries, teacher, transaction, ct);
    }

    private async Task<Cycle> AdvanceAfterReviewsAsync(Guid cycleId, int expectedVersion, Transition action,
        RemarkExceptionInput[] exceptions, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockAsync(cycleId, ct);
        var cycle = await unitOfWork.ReviewCycles.FindWithDetailsForUpdateAsync(cycleId, ct)
            ?? throw DomainException.NotFound();
        var teacher = await access.RequireTeacherAsync(cycle.CourseId, ct);
        cycle.Advance(expectedVersion);

        var entries = action == Transition.CloseWithExceptions
            ? await unitOfWork.ReviewEntries.ListForUpdateAsync(cycleId, ct)
            : await unitOfWork.ReviewEntries.ListForCycleAsync(cycleId, ct);
        var blockers = await CompletionReadiness.InspectAsync(cycle, entries, action, store, ct);
        if (blockers.Length != 0)
            throw new TransitionBlockedException(blockers, "Устраните препятствия для перехода.");

        if (action == Transition.OpenRework)
        {
            cycle.State = CycleState.Rework;
            audit.Record(cycle.CourseId, teacher.UserId, "cycle", cycle.Id, "openRework",
                new { cycle.Version, reviewsCompleted = entries.Count(e => e.CurrentCompletion() != null) },
                fromState: "review", toState: "rework");
        }
        else if (action == Transition.CloseWithExceptions)
        {
            var reasons = RemarkExceptionValidator.Validate(entries, exceptions);
            cycle.State = CycleState.CompletedWithExceptions;
            cycle.ClosedAt = clock.GetUtcNow().ToMicrosecondPrecision();
            ExcludeOpenRemarks(cycle, entries, r => reasons[r.Id]);
            audit.Record(cycle.CourseId, teacher.UserId, "cycle", cycle.Id, "closeWithExceptions",
                new { cycle.Version, cycle.ClosedAt, excludedRemarks = reasons.Keys },
                fromState: "rework", toState: "completedWithExceptions");
        }
        else
        {
            cycle.State = CycleState.Completed;
            cycle.ClosedAt = clock.GetUtcNow().ToMicrosecondPrecision();
            audit.Record(cycle.CourseId, teacher.UserId, "cycle", cycle.Id, "close",
                new { cycle.Version, cycle.ClosedAt, reviewsCompleted = entries.Length },
                fromState: "rework", toState: "completed");
        }
        return await SaveTransitionAsync(cycle, entries, teacher, transaction, ct);
    }

    private async Task<Cycle> SaveTransitionAsync(ReviewCycle cycle, ReviewEntry[] entries, CourseMembership teacher,
        IUnitOfWorkTransaction transaction, CancellationToken ct)
    {
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        var summaries = entries.Select(e => views.Summary(e, roster, [Role.Teacher], cycle)).ToArray();
        return await views.OverviewAsync(cycle, summaries, teacher, entries.ToCounts(), ct);
    }

    private void ExcludeOpenRemarks(ReviewCycle cycle, ReviewEntry[] entries, Func<Remark, string> reason)
    {
        foreach (var remark in entries.SelectMany(e => e.Remarks).Where(r => r.IsOpen()))
        {
            var previous = JsonNamingPolicy.CamelCase.ConvertName(remark.State.ToString());
            var item = new ReviewException
            {
                CycleId = cycle.Id,
                ReviewEntryId = remark.ReviewEntryId,
                TargetType = IssueTarget.Remark,
                TargetId = remark.Id,
                RemarkId = remark.Id,
                Reason = reason(remark),
                CreatedAt = cycle.ClosedAt!.Value,
                CreatedBy = access.Current.Id
            };
            unitOfWork.ReviewExceptions.Add(item);
            remark.State = RemarkState.Excluded;
            remark.Version++;
            audit.Record(cycle.CourseId, item.CreatedBy, "remark", remark.Id, "excludeRemark",
                new { remark.Version, exceptionId = item.Id, remark.ReviewEntryId, item.CreatedAt },
                reason: item.Reason, fromState: previous, toState: "excluded");
        }
    }

    public async Task<Cycle> OpenReviewAsync(Guid cycleId, OpenReviewInput input, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockAsync(cycleId, ct);
        var cycle = await unitOfWork.ReviewCycles.FindWithDetailsForUpdateAsync(cycleId, ct)
            ?? throw DomainException.NotFound();
        var teacher = await access.RequireTeacherAsync(cycle.CourseId, ct);
        cycle.Advance(input.ExpectedVersion);

        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var entries = await unitOfWork.ReviewEntries.ListForUpdateAsync(cycleId, ct);
        var blockers = await ReviewReadiness.InspectAsync(cycle, entries, roster, store, ct);
        if (blockers.Length != 0)
            throw new TransitionBlockedException(blockers, "Устраните препятствия для перехода.");

        foreach (var entry in entries)
        {
            entry.ReviewVersionId = entry.Versions.SingleOrDefault(v => v.Number == 1)?.Id;
            entry.Version++;
        }
        cycle.State = CycleState.Review;
        audit.Record(cycle.CourseId, teacher.UserId, "cycle", cycle.Id, "openReview",
            new { cycle.Version, entries = entries.Select(e => new { e.Id, e.ReviewVersionId }) },
            fromState: "submission", toState: "review");
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var summaries = entries.Select(e => views.Summary(e, roster, [Role.Teacher], cycle)).ToArray();
        return await views.OverviewAsync(cycle, summaries, teacher, entries.ToCounts(), ct);
    }
}
