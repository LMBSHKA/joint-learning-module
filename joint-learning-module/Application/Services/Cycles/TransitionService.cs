using Application.DTO.Cycles;
using Application.Enums;
using Application.Exceptions;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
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
    TimeProvider clock) : ITransitionService
{
    public async Task<Readiness> CheckAsync(Guid cycleId, CancellationToken ct)
    {
        var cycle = await unitOfWork.ReviewCycles.FindWithDetailsAsync(cycleId, ct)
            ?? throw DomainException.NotFound();
        await access.RequireTeacherAsync(cycle.CourseId, ct);
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var entries = await unitOfWork.ReviewEntries.ListForCycleAsync(cycleId, ct);
        var issues = CycleReadiness.Inspect(cycle, entries, roster, clock.GetUtcNow()).ToArray();
        return new Readiness(cycle.ToRef(), Transition.Start, issues.Length == 0, issues,
            new Counts(entries.Length), [], issues.Length == 0 ? [AllowedAction.Start] : []);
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
}
