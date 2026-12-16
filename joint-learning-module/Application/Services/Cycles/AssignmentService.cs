using Application.DTO.Courses;
using Application.DTO.Cycles;
using Application.DTO.Entries;
using Application.Enums;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Records;
using Application.Rules;
using Application.Validation;
using Models.Entities;
using Models.Exceptions;

namespace Application.Services.Cycles;

public sealed class AssignmentService(
    IUnitOfWork unitOfWork,
    IDraftEditor editor,
    ICourseAccessService access,
    ITeamDirectory directory,
    ICycleViews views,
    IEntryService entries,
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

    public async Task<Entry> ReplaceAssignmentAsync(Guid entryId, ReplacementInput input, CancellationToken ct)
    {
        var snapshot = await unitOfWork.ReviewEntries.FindWithCycleAsync(entryId, ct) ?? throw DomainException.NotFound();
        await access.RequireTeacherAsync(snapshot.Cycle.CourseId, ct);
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        await unitOfWork.ReviewCycles.LockAsync(snapshot.CycleId, ct);
        var entry = await unitOfWork.ReviewEntries.FindForReviewAsync(entryId, forUpdate: true, ct)
            ?? throw DomainException.NotFound();
        entry.Advance(input.ExpectedVersion);
        if (!CycleRules.CanReplaceAssignment(entry.Cycle))
            throw DomainException.Blocked();
        var now = clock.GetUtcNow();
        if (now >= CycleRules.NextDueAt(entry.Cycle))
            throw new DomainException("DEADLINE_EXPIRED", "Срок этапа истёк.");
        if (!InputText.IsValid(input.Reason, 2000))
            throw DomainException.Invalid(new() { ["reason"] = ["Укажите причину замены в пределах 2000 символов."] });

        var roster = await directory.LoadAsync(entry.Cycle.CourseId, ct);
        var options = roster.Options(entry.TeamId);
        var reviewer = input.Role == AssignmentRole.Reviewer;
        var previousAssignment = reviewer ? entry.ActiveAssignment() ?? throw DomainException.Blocked() : null;
        var previous = previousAssignment?.Reviewer ?? entry.Coordinator;
        var candidates = reviewer ? options.Reviewers : options.Coordinators;
        var candidate = candidates.SingleOrDefault(c => c.User.Id == input.UserId && c.Eligible);
        if (candidate == null || candidate.User.Id == previous.Id)
            throw DomainException.Invalid(new() { ["userId"] = ["Выберите другого доступного участника для этой роли."] });

        var reason = input.Reason.Trim();
        var changedAt = now.ToMicrosecondPrecision();
        ReviewerAssignment? replacement = null;
        if (previousAssignment != null)
        {
            previousAssignment.EndedAt = changedAt;
            // End the old assignment before claiming the unique active slot.
            await unitOfWork.SaveChangesAsync(ct);
            replacement = new ReviewerAssignment
            {
                ReviewEntryId = entryId, ReviewerId = candidate.User.Id, AssignedAt = changedAt, Reason = reason
            };
            unitOfWork.ReviewerAssignments.Add(replacement);
        }
        else
            entry.CoordinatorId = candidate.User.Id;

        var teacher = access.Current;
        audit.Record(entry.Cycle.CourseId, teacher.Id, "entry", entryId, "replaceAssignment",
            new ReplacementEvent(entry.Version, input.Role, new UserInfo(previous.Id, previous.DisplayName),
                candidate.User, teacher.DisplayName, changedAt, previousAssignment?.Id, replacement?.Id), reason: reason);
        await unitOfWork.SaveChangesAsync(ct);
        var result = await entries.GetAsync(entryId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }
}
