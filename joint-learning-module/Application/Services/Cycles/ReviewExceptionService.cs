using Application.DTO.Cycles;
using Application.Enums;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Rules;
using Application.Validation;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Cycles;

public sealed class ReviewExceptionService(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    ITransitionService transitions,
    IAuditTrail audit,
    TimeProvider clock) : IReviewExceptionService
{
    public async Task<Readiness> AddAsync(Guid cycleId, AddExceptionInput input, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockAsync(cycleId, ct);
        var cycle = await unitOfWork.ReviewCycles.FindWithDetailsForUpdateAsync(cycleId, ct)
            ?? throw DomainException.NotFound();
        var teacher = await access.RequireTeacherAsync(cycle.CourseId, ct);
        cycle.Advance(input.ExpectedVersion);
        if (input.TargetType is not (IssueTarget.Work or IssueTarget.Review))
            throw DomainException.Invalid(new() { ["targetType"] = ["Выберите пропуск работы или рецензии."] });
        if (!InputText.IsValid(input.Reason, 2000))
            throw DomainException.Invalid(new() { ["reason"] = ["Укажите основание пропуска в пределах 2000 символов."] });

        var entry = await unitOfWork.ReviewEntries.FindForReviewAsync(input.TargetId, forUpdate: true, ct);
        if (entry == null || entry.CycleId != cycleId)
            throw DomainException.NotFound();
        if (CycleRules.MissingTarget(cycle, entry) != input.TargetType)
            throw DomainException.Blocked();

        entry.Version++;
        var item = new ReviewException
        {
            CycleId = cycleId,
            ReviewEntryId = entry.Id,
            TargetType = input.TargetType,
            TargetId = entry.Id,
            Reason = input.Reason.Trim(),
            CreatedAt = clock.GetUtcNow().ToMicrosecondPrecision(),
            CreatedBy = teacher.UserId
        };
        unitOfWork.ReviewExceptions.Add(item);
        audit.Record(cycle.CourseId, teacher.UserId, "cycle", cycleId, "addException",
            new { cycle.Version, exceptionId = item.Id, item.TargetType, item.TargetId, item.CreatedAt },
            reason: item.Reason);
        await unitOfWork.SaveChangesAsync(ct);
        var action = item.TargetType == IssueTarget.Work ? Transition.OpenReview : Transition.OpenRework;
        var readiness = await transitions.CheckAsync(cycleId, action, ct);
        await transaction.CommitAsync(ct);
        return readiness;
    }
}
