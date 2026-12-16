using Application.DTO.Cycles;
using Application.Exceptions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Mapping;
using Application.Validation;
using Models.Entities;
using Models.Exceptions;

namespace Application.Services.Cycles;

public sealed class DraftService(
    IUnitOfWork unitOfWork,
    ICourseAccessService access,
    IDraftEditor editor,
    ICycleViews views,
    IAuditTrail audit,
    TimeProvider clock) : IDraftService
{
    public async Task<Settings> CreateAsync(Guid assignmentId, SettingsInput input, CancellationToken ct)
    {
        var assignment = await unitOfWork.Assignments.FindForUpdateAsync(assignmentId, ct)
            ?? throw DomainException.NotFound();
        var teacher = await access.RequireTeacherAsync(assignment.CourseId, ct);
        if (teacher.Course.ClosedAt != null)
            throw DomainException.Blocked();

        var existingId = await unitOfWork.ReviewCycles.FindIdByAssignmentAsync(assignmentId, ct);
        if (existingId.HasValue)
            throw DomainException.CycleExists(existingId.Value);

        var cycle = new ReviewCycle
        {
            Assignment = assignment,
            Course = await unitOfWork.Courses.FindForUpdateAsync(assignment.CourseId, ct)
                ?? throw DomainException.NotFound(),
            CreatedBy = teacher.UserId,
            CreatedAt = clock.GetUtcNow()
        };
        ApplySettings(cycle, input);
        unitOfWork.ReviewCycles.Add(cycle);
        audit.Record(cycle.CourseId, teacher.UserId, "cycle", cycle.Id, "createCycle",
            new { Deadlines = cycle.ToDeadlines(), Criteria = cycle.ToCriteria() }, toState: "draft");
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (PersistenceException)
        {
            // The assignment's unique index also guards two simultaneous creations.
            existingId = await unitOfWork.ReviewCycles.FindIdByAssignmentAsync(assignmentId, ct);
            if (existingId.HasValue)
                throw DomainException.CycleExists(existingId.Value);
            throw;
        }
        return await views.SettingsAsync(cycle, ct);
    }

    public async Task<Settings> GetAsync(Guid cycleId, CancellationToken ct)
    {
        var cycle = await unitOfWork.ReviewCycles.FindWithDetailsAsync(cycleId, ct)
            ?? throw DomainException.NotFound();
        await access.RequireTeacherAsync(cycle.CourseId, ct);
        return await views.SettingsAsync(cycle, ct);
    }

    public async Task<Settings> UpdateAsync(Guid cycleId, UpdateSettings input, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        var cycle = await editor.EditAsync(cycleId, input.ExpectedVersion, ct);
        var previous = new { Deadlines = cycle.ToDeadlines(), Criteria = cycle.ToCriteria() };
        unitOfWork.ReviewCriteria.RemoveRange(cycle.Criteria);
        cycle.Criteria.Clear();
        ApplySettings(cycle, new SettingsInput(input.Deadlines, input.Criteria));
        unitOfWork.ReviewCriteria.AddRange(cycle.Criteria);
        audit.Record(cycle.CourseId, access.Current.Id, "cycle", cycle.Id, "editSettings",
            new { previous, Deadlines = cycle.ToDeadlines(), Criteria = cycle.ToCriteria() });
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await views.SettingsAsync(cycle, ct);
    }

    private static void ApplySettings(ReviewCycle cycle, SettingsInput settings)
    {
        CriteriaValidator.Validate(settings.Criteria);
        cycle.Criteria.AddRange(settings.Criteria.Select(item => new ReviewCriterion
        {
            CycleId = cycle.Id,
            Position = item.Position,
            Title = item.Title.Trim(),
            Description = item.Description?.Trim()
        }));

        cycle.SubmissionDueAt = settings.Deadlines.SubmissionDueAt.ToUniversalTime();
        cycle.ReviewDueAt = settings.Deadlines.ReviewDueAt.ToUniversalTime();
        cycle.ReworkDueAt = settings.Deadlines.ReworkDueAt.ToUniversalTime();
    }
}
