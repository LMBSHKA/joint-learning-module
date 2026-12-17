using Application.DTO.Cycles;
using Application.Enums;
using Application.Exceptions;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Interfaces.Storage;
using Application.Mapping;
using Application.Rules;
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
            Transition.OpenRework or Transition.Close =>
                (await CompletionReadiness.InspectAsync(cycle, entries, action, store, ct),
                    action == Transition.OpenRework ? AllowedAction.OpenRework : AllowedAction.Close),
            _ => throw DomainException.Invalid(new() { ["action"] = ["Укажите доступный переход."] })
        };
        AllowedAction[] actions = issues.Length == 0 ? [next] : [];
        if (issues.Any(i => i.Code is "MISSING_WORK" or "MISSING_REVIEW" &&
            entries.Any(e => e.Id == i.TargetId && CycleRules.MissingTarget(cycle, e) == i.TargetType)))
            actions = [AllowedAction.AddException];
        return new Readiness(cycle.ToRef(), action, issues.Length == 0, issues, entries.ToCounts(),
            entries.ToExceptions(), actions);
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
        AdvanceAfterReviewsAsync(cycleId, input.ExpectedVersion, Transition.OpenRework, ct);

    public Task<Cycle> CloseAsync(Guid cycleId, CloseInput input, CancellationToken ct) =>
        AdvanceAfterReviewsAsync(cycleId, input.ExpectedVersion, Transition.Close, ct);

    private async Task<Cycle> AdvanceAfterReviewsAsync(Guid cycleId, int expectedVersion, Transition action,
        CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockAsync(cycleId, ct);
        var cycle = await unitOfWork.ReviewCycles.FindWithDetailsForUpdateAsync(cycleId, ct)
            ?? throw DomainException.NotFound();
        var teacher = await access.RequireTeacherAsync(cycle.CourseId, ct);
        cycle.Advance(expectedVersion);

        var entries = await unitOfWork.ReviewEntries.ListForCycleAsync(cycleId, ct);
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
        else
        {
            cycle.State = CycleState.Completed;
            cycle.ClosedAt = clock.GetUtcNow();
            audit.Record(cycle.CourseId, teacher.UserId, "cycle", cycle.Id, "close",
                new { cycle.Version, cycle.ClosedAt, reviewsCompleted = entries.Length },
                fromState: "rework", toState: "completed");
        }
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        var summaries = entries.Select(e => views.Summary(e, roster, [Role.Teacher], cycle)).ToArray();
        return await views.OverviewAsync(cycle, summaries, teacher, entries.ToCounts(), ct);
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
        var entries = await unitOfWork.ReviewEntries.ListForPinningAsync(cycleId, ct);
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
