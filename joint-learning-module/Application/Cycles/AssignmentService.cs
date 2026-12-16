using Data;
using Microsoft.EntityFrameworkCore;
using Models;

namespace Application.Cycles;

public interface IAssignmentService
{
    Task<Settings> ReplaceAsync(Guid cycleId, UpdateEntries input, CancellationToken ct);
}

public sealed class AssignmentService(ReviewDb db, DraftService drafts, CourseAccessService access,
    TeamDirectory directory, CycleViews views, AuditTrail audit, TimeProvider clock) : IAssignmentService
{
    public async Task<Settings> ReplaceAsync(Guid cycleId, UpdateEntries input, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var cycle = await drafts.EditAsync(cycleId, input.ExpectedVersion, ct);
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        Validate(input.Entries, roster);

        var existing = await db.ReviewEntries.Include(e => e.Assignments).Where(e => e.CycleId == cycleId)
            .ToDictionaryAsync(e => e.TeamId, ct);
        var previous = existing.Values.Select(e => new
        {
            e.Id, e.TeamId, e.CoordinatorId, ReviewerId = e.Assignments.SingleOrDefault(a => a.EndedAt == null)?.ReviewerId
        }).ToArray();

        var now = clock.GetUtcNow();
        var assignments = new List<ReviewerAssignment>();
        foreach (var item in input.Entries)
        {
            if (!existing.Remove(item.TeamId, out var entry))
            {
                entry = new ReviewEntry { CycleId = cycleId, TeamId = item.TeamId, CoordinatorId = item.CoordinatorId };
                db.ReviewEntries.Add(entry);
            }
            else
            {
                var current = entry.Assignments.SingleOrDefault(a => a.EndedAt == null);
                if (current?.ReviewerId == item.ReviewerId && current.Reason == item.Reason.Trim()
                    && entry.CoordinatorId == item.CoordinatorId)
                    continue;

                entry.CoordinatorId = item.CoordinatorId;
                entry.Version++;
                if (current != null)
                    current.EndedAt = now;
            }
            assignments.Add(new ReviewerAssignment
            {
                ReviewEntryId = entry.Id, ReviewerId = item.ReviewerId, AssignedAt = now, Reason = item.Reason.Trim()
            });
        }
        db.ReviewerAssignments.RemoveRange(existing.Values.SelectMany(e => e.Assignments));
        db.ReviewEntries.RemoveRange(existing.Values);
        // Release the partial unique index before inserting replacement assignments.
        await audit.SaveAsync(ct);
        db.ReviewerAssignments.AddRange(assignments);
        audit.Record(cycle.CourseId, access.Current.Id, "cycle", cycleId,
            "editEntries", new { previous, input.Entries });
        await audit.SaveAsync(ct);
        var settings = await views.SettingsAsync(cycle, ct);
        await transaction.CommitAsync(ct);
        return settings;
    }

    private static void Validate(EntryInput[] input, TeamDirectory.Roster roster)
    {
        var errors = new Dictionary<string, string[]>();
        var teams = new HashSet<Guid>();
        for (var i = 0; i < input.Length; i++)
        {
            var item = input[i];
            var field = $"entries[{i}]";
            if (item == null)
            {
                errors[field] = ["Укажите назначение."];
                continue;
            }

            if (!roster.ContainsTeam(item.TeamId) || !teams.Add(item.TeamId))
                errors[$"{field}.teamId"] = ["Выберите команду курса один раз."];
            if (!roster.IsAuthor(item.TeamId, item.CoordinatorId))
                errors[$"{field}.coordinatorId"] = ["Координатор должен входить в команду авторов."];
            if (!roster.CanReview(item.TeamId, item.ReviewerId))
                errors[$"{field}.reviewerId"] = ["Выберите рецензента из другой команды этого курса."];
            if (!InputText.IsValid(item.Reason, 2000))
                errors[$"{field}.reason"] = ["Укажите основание от 1 до 2000 символов."];
        }
        if (errors.Count != 0)
            throw DomainException.Invalid(errors);
    }
}
