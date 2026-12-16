using Data;
using Microsoft.EntityFrameworkCore;
using Models;

namespace Application.Cycles;

public interface IDraftService
{
    Task<Settings> CreateAsync(Guid assignmentId, SettingsInput input, CancellationToken ct);
    Task<Settings> GetAsync(Guid cycleId, CancellationToken ct);
    Task<Settings> UpdateAsync(Guid cycleId, UpdateSettings input, CancellationToken ct);
}

public sealed class DraftService(ReviewDb db, CourseAccessService access, CycleViews views, AuditTrail audit, TimeProvider clock) : IDraftService
{
    public async Task<Settings> CreateAsync(Guid assignmentId, SettingsInput input, CancellationToken ct)
    {
        var assignment = await db.Assignments.SingleOrDefaultAsync(a => a.Id == assignmentId, ct)
            ?? throw DomainException.NotFound();
        var teacher = await access.RequireTeacherAsync(assignment.CourseId, ct);
        if (teacher.Course.ClosedAt != null)
            throw DomainException.Blocked();

        var existingId = await FindCycleIdAsync(assignmentId, ct);
        if (existingId.HasValue)
            throw DomainException.CycleExists(existingId.Value);

        var cycle = new ReviewCycle
        {
            Assignment = assignment,
            Course = await db.Courses.FindAsync([assignment.CourseId], ct) ?? throw DomainException.NotFound(),
            CreatedBy = teacher.UserId,
            CreatedAt = clock.GetUtcNow()
        };
        ApplySettings(cycle, input);
        db.ReviewCycles.Add(cycle);
        audit.Record(cycle.CourseId, teacher.UserId, "cycle", cycle.Id, "createCycle",
            new { Deadlines = cycle.ToDeadlines(), Criteria = cycle.ToCriteria() }, toState: "draft");
        try
        {
            await audit.SaveAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The assignment's unique index also guards two simultaneous creations.
            existingId = await FindCycleIdAsync(assignmentId, ct);
            if (existingId.HasValue)
                throw DomainException.CycleExists(existingId.Value);
            throw;
        }
        return await views.SettingsAsync(cycle, ct);
    }

    private Task<Guid?> FindCycleIdAsync(Guid assignmentId, CancellationToken ct) =>
        db.ReviewCycles.Where(c => c.AssignmentId == assignmentId).Select(c => (Guid?)c.Id).SingleOrDefaultAsync(ct);

    public async Task<Settings> GetAsync(Guid cycleId, CancellationToken ct)
    {
        var cycle = await LoadAsync(cycleId, ct);
        await access.RequireTeacherAsync(cycle.CourseId, ct);
        return await views.SettingsAsync(cycle, ct);
    }

    public async Task<Settings> UpdateAsync(Guid cycleId, UpdateSettings input, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var cycle = await EditAsync(cycleId, input.ExpectedVersion, ct);
        var previous = new { Deadlines = cycle.ToDeadlines(), Criteria = cycle.ToCriteria() };
        db.ReviewCriteria.RemoveRange(cycle.Criteria);
        cycle.Criteria.Clear();
        ApplySettings(cycle, new SettingsInput(input.Deadlines, input.Criteria));
        db.ReviewCriteria.AddRange(cycle.Criteria);
        audit.Record(cycle.CourseId, access.Current.Id, "cycle", cycle.Id, "editSettings",
            new { previous, Deadlines = cycle.ToDeadlines(), Criteria = cycle.ToCriteria() });
        await audit.SaveAsync(ct);
        await transaction.CommitAsync(ct);
        return await views.SettingsAsync(cycle, ct);
    }

    internal async Task<ReviewCycle> EditAsync(Guid id, int expectedVersion, CancellationToken ct)
    {
        var cycle = await LoadAsync(id, ct);
        await access.RequireTeacherAsync(cycle.CourseId, ct);
        AuditTrail.Advance(cycle, expectedVersion);
        if (cycle.State != CycleState.Draft || cycle.Course.ClosedAt != null)
            throw DomainException.Blocked();

        // Reserve the aggregate version before replacing children in this transaction.
        await audit.SaveAsync(ct);
        return cycle;
    }

    internal async Task<ReviewCycle> LoadAsync(Guid id, CancellationToken ct) =>
        await db.ReviewCycles.Include(c => c.Course).Include(c => c.Assignment).Include(c => c.Criteria)
            .SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw DomainException.NotFound();

    private static void ApplySettings(ReviewCycle cycle, SettingsInput settings)
    {
        var errors = new Dictionary<string, string[]>();
        var positions = new HashSet<int>();
        for (var i = 0; i < settings.Criteria.Length; i++)
        {
            var item = settings.Criteria[i];
            if (item == null)
            {
                errors[$"criteria[{i}]"] = ["Укажите критерий."];
                continue;
            }
            if (item.Position is < 1 or > 5 || !positions.Add(item.Position))
                errors[$"criteria[{i}].position"] = ["Укажите уникальную позицию от 1 до 5."];
            if (!InputText.IsValid(item.Title, 200))
                errors[$"criteria[{i}].title"] = ["Укажите название от 1 до 200 символов."];
            if (item.Description != null && !InputText.IsValid(item.Description, 2000))
                errors[$"criteria[{i}].description"] = ["Укажите описание от 1 до 2000 символов или уберите его."];

            cycle.Criteria.Add(new ReviewCriterion
            {
                Position = item.Position,
                Title = item.Title?.Trim() ?? "",
                Description = item.Description?.Trim()
            });
        }
        if (errors.Count != 0)
            throw DomainException.Invalid(errors);

        cycle.SubmissionDueAt = settings.Deadlines.SubmissionDueAt.ToUniversalTime();
        cycle.ReviewDueAt = settings.Deadlines.ReviewDueAt.ToUniversalTime();
        cycle.ReworkDueAt = settings.Deadlines.ReworkDueAt.ToUniversalTime();
    }
}
