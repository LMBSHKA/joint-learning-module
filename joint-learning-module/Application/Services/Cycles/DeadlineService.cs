using Application.DTO.Cycles;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Records;
using Application.Rules;
using Application.Validation;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Cycles;

public sealed class DeadlineService(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    ICycleQueries queries,
    IAuditTrail audit,
    TimeProvider clock) : IDeadlineService
{
    public async Task<Cycle> ExtendAsync(Guid cycleId, ExtendDeadlineInput input, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockAsync(cycleId, ct);
        var cycle = await unitOfWork.ReviewCycles.FindWithDetailsForUpdateAsync(cycleId, ct)
            ?? throw DomainException.NotFound();
        await access.RequireTeacherAsync(cycle.CourseId, ct);
        cycle.Advance(input.ExpectedVersion);
        if (cycle.Course.ClosedAt != null || cycle.ClosedAt != null ||
            CycleRules.NextDueAt(cycle) is not { } previous)
            throw DomainException.Blocked();

        var dueAt = input.DueAt.ToUniversalTime().ToMicrosecondPrecision();
        var errors = new Dictionary<string, string[]>();
        if (!InputText.IsValid(input.Reason, 2000))
            errors["reason"] = ["Укажите основание продления в пределах 2000 символов."];
        if (dueAt <= clock.GetUtcNow() || dueAt <= previous)
            errors["dueAt"] = ["Укажите будущий срок позже прежнего."];
        else if (!CycleRules.InDeadlineOrder(cycle, dueAt))
            errors["dueAt"] = ["Сдача завершается раньше рецензирования, а рецензирование раньше доработки."];
        if (errors.Count != 0)
            throw DomainException.Invalid(errors);

        switch (cycle.State)
        {
            case CycleState.Submission:
                cycle.SubmissionDueAt = dueAt;
                break;
            case CycleState.Review:
                cycle.ReviewDueAt = dueAt;
                break;
            case CycleState.Rework:
                cycle.ReworkDueAt = dueAt;
                break;
        }
        var teacher = access.Current;
        audit.Record(cycle.CourseId, teacher.Id, "cycle", cycle.Id, "extendDeadline",
            new DeadlineEvent(cycle.Version, cycle.State, previous, dueAt, teacher.DisplayName),
            reason: input.Reason.Trim());
        await unitOfWork.SaveChangesAsync(ct);
        var result = await queries.GetAsync(cycleId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }
}
