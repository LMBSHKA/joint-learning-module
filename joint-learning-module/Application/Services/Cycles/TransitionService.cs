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
        var issues = action switch
        {
            Transition.Start => CycleReadiness.Inspect(cycle, entries, roster, clock.GetUtcNow()).ToArray(),
            Transition.OpenReview => await ReviewReadiness.InspectAsync(cycle, entries, roster, store, ct),
            _ => throw DomainException.Invalid(new() { ["action"] = ["Укажите доступный переход."] })
        };
        var next = action == Transition.Start ? AllowedAction.Start : AllowedAction.OpenReview;
        var counts = new Counts(entries.Length, entries.Count(e => e.Versions.Count > 0));
        return new Readiness(cycle.ToRef(), action, issues.Length == 0, issues, counts,
            [], issues.Length == 0 ? [next] : []);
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
        return cycle.ToOverview(summaries, teacher);
    }

    public async Task<Cycle> OpenReviewAsync(Guid cycleId, OpenReviewInput input, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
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
            entry.ReviewVersionId = entry.Versions.Single(v => v.Number == 1).Id;
            entry.Version++;
        }
        cycle.State = CycleState.Review;
        audit.Record(cycle.CourseId, teacher.UserId, "cycle", cycle.Id, "openReview",
            new { cycle.Version, entries = entries.Select(e => new { e.Id, e.ReviewVersionId }) },
            fromState: "submission", toState: "review");
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var summaries = entries.Select(e => views.Summary(e, roster, [Role.Teacher], cycle)).ToArray();
        return cycle.ToOverview(summaries, teacher);
    }
}
