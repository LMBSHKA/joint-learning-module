using Application.DTO.Cycles;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Validation;
using Models.Entities;

namespace Application.Services.Cycles;

public sealed class AssignmentService(
    IUnitOfWork unitOfWork,
    IDraftEditor editor,
    ICourseAccessService access,
    ITeamDirectory directory,
    ICycleViews views,
    IAuditTrail audit,
    TimeProvider clock) : IAssignmentService
{
    public async Task<Settings> ReplaceAsync(Guid cycleId, UpdateEntries input, CancellationToken ct)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        var cycle = await editor.EditAsync(cycleId, input.ExpectedVersion, ct);
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        EntryValidator.Validate(input.Entries, roster);

        var existing = await unitOfWork.ReviewEntries.GetByTeamForUpdateAsync(cycleId, ct);
        var previous = existing.Values.Select(e => new
        {
            e.Id, e.TeamId, e.CoordinatorId, ReviewerId = e.ActiveAssignment()?.ReviewerId
        }).ToArray();

        var now = clock.GetUtcNow();
        var assignments = new List<ReviewerAssignment>();
        foreach (var item in input.Entries)
        {
            var reason = item.Reason.Trim();
            if (!existing.Remove(item.TeamId, out var entry))
            {
                entry = new ReviewEntry
                {
                    CycleId = cycleId,
                    TeamId = item.TeamId,
                    CoordinatorId = item.CoordinatorId
                };
                unitOfWork.ReviewEntries.Add(entry);
            }
            else
            {
                var current = entry.ActiveAssignment();
                if (current?.ReviewerId == item.ReviewerId && current.Reason == reason
                    && entry.CoordinatorId == item.CoordinatorId)
                    continue;

                entry.CoordinatorId = item.CoordinatorId;
                entry.Version++;
                if (current != null)
                    current.EndedAt = now;
            }
            assignments.Add(new ReviewerAssignment
            {
                ReviewEntryId = entry.Id,
                ReviewerId = item.ReviewerId,
                AssignedAt = now,
                Reason = reason
            });
        }

        unitOfWork.ReviewerAssignments.RemoveRange(existing.Values.SelectMany(e => e.Assignments));
        unitOfWork.ReviewEntries.RemoveRange(existing.Values);

        // Release the partial unique index before inserting replacement assignments.
        await unitOfWork.SaveChangesAsync(ct);
        unitOfWork.ReviewerAssignments.AddRange(assignments);
        audit.Record(cycle.CourseId, access.Current.Id, "cycle", cycleId,
            "editEntries", new { previous, input.Entries });
        await unitOfWork.SaveChangesAsync(ct);
        var settings = await views.SettingsAsync(cycle, ct);
        await transaction.CommitAsync(ct);
        return settings;
    }
}
