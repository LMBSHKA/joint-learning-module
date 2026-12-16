using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Models.Entities;
using Models.Enums;
using Models.Exceptions;

namespace Application.Services.Cycles;

public sealed class DraftEditor(IUnitOfWork unitOfWork, ICourseAccessService access) : IDraftEditor
{
    public async Task<ReviewCycle> EditAsync(Guid cycleId, int expectedVersion, CancellationToken ct)
    {
        var cycle = await unitOfWork.ReviewCycles.FindWithDetailsForUpdateAsync(cycleId, ct)
            ?? throw DomainException.NotFound();
        await access.RequireTeacherAsync(cycle.CourseId, ct);
        cycle.Advance(expectedVersion);
        if (cycle.State != CycleState.Draft || cycle.Course.ClosedAt != null)
            throw DomainException.Blocked();

        // Reserve the aggregate version before replacing children in this transaction.
        await unitOfWork.SaveChangesAsync(ct);
        return cycle;
    }
}
