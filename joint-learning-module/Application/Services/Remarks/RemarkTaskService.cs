using Application.DTO.Remarks;
using Application.Enums;
using Application.Exceptions;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Records;
using Application.Rules;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Remarks;

public sealed class RemarkTaskService(
    IUnitOfWork unitOfWork,
    IRemarkAccess access,
    IRemarkService remarks,
    IAuditTrail audit,
    TimeProvider clock) : IRemarkTaskService
{
    public async Task<AssigneeOptions> AssigneesAsync(Guid remarkId, CancellationToken ct)
    {
        var context = await RequireCoordinatorAsync(remarkId, expectedVersion: null, ct);
        return new AssigneeOptions(remarkId, context.Remark.Version,
            context.Roster.Authors(context.Entry.TeamId), context.Entry.Cycle.ReworkDueAt);
    }

    public async Task<RemarkCard> AcceptAsync(Guid remarkId, AcceptRemarkInput input, CancellationToken ct)
    {
        var context = await RequireCoordinatorAsync(remarkId, input.ExpectedVersion, ct);
        var (entry, remark, roster, _) = context;
        var now = clock.GetUtcNow();
        var errors = new Dictionary<string, string[]>();
        if (!roster.IsAuthor(entry.TeamId, input.AssigneeId))
            errors["assigneeId"] = ["Выберите действующего участника команды авторов."];
        if (input.DueAt <= now || input.DueAt > entry.Cycle.ReworkDueAt)
            errors["dueAt"] = ["Укажите будущий срок не позже окончания доработки."];
        if (errors.Count != 0)
            throw DomainException.Invalid(errors);

        remark.State = RemarkState.Accepted;
        remark.Task = new RemarkTask
        {
            RemarkId = remarkId,
            AssigneeId = input.AssigneeId,
            DueAt = input.DueAt.ToUniversalTime(),
            CreatedBy = entry.CoordinatorId,
            CreatedAt = now
        };
        audit.Record(entry.Cycle.CourseId, entry.CoordinatorId, "remark", remarkId, "acceptRemark",
            new { remark.Version, remark.Task.AssigneeId, remark.Task.DueAt, remark.Task.CreatedAt },
            fromState: "new", toState: "accepted");
        try
        {
            // EF commits the task, acceptance and event in one transaction.
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (PersistenceException)
        {
            var current = await unitOfWork.Remarks.GetByIdAsync(remarkId, ct);
            if (current != null && current.Version != input.ExpectedVersion)
                throw DomainException.Conflict(current.Version);
            throw;
        }
        return await remarks.GetAsync(remarkId, ct);
    }

    private async Task<VisibleRemark> RequireCoordinatorAsync(Guid remarkId, int? expectedVersion, CancellationToken ct)
    {
        var context = await access.RequireVisibleAsync(remarkId, forUpdate: expectedVersion.HasValue, ct);
        if (!context.Roles.Contains(Role.Coordinator))
            throw DomainException.Forbidden();
        if (expectedVersion.HasValue)
            context.Remark.Advance(expectedVersion.Value);
        if (!RemarkRules.CanAccept(context))
            throw DomainException.Blocked();
        if (clock.GetUtcNow() >= CycleRules.NextDueAt(context.Entry.Cycle))
            throw new DomainException("DEADLINE_EXPIRED", "Срок этапа истёк.");
        return context;
    }
}
