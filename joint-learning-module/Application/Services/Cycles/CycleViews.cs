using System.Text.Json;
using Application.DTO.Courses;
using Application.DTO.Cycles;
using Application.DTO.Teams;
using Application.Enums;
using Application.Extensions;
using Application.Interfaces.Persistence;
using Application.Interfaces.Services;
using Application.Mapping;
using Application.Records;
using Application.Rules;
using Application.Teams;
using Models.Entities;
using Models.Enums;

namespace Application.Services.Cycles;

public sealed class CycleViews(
    IUnitOfWork unitOfWork,
    ITeamDirectory directory,
    TimeProvider clock) : ICycleViews
{
    public async Task<Settings> SettingsAsync(ReviewCycle cycle, CancellationToken ct)
    {
        var roster = await directory.LoadAsync(cycle.CourseId, ct);
        var entries = await unitOfWork.ReviewEntries.ListForCycleAsync(cycle.Id, ct);
        var summaries = entries.Select(e => Summary(e, roster, [Role.Teacher], cycle)).ToArray();
        return cycle.ToSettings(summaries, clock.GetUtcNow());
    }

    public async Task<Cycle> OverviewAsync(ReviewCycle cycle, EntrySummary[] entries, CourseMembership member,
        Counts counts, CancellationToken ct)
    {
        var extensions = member.Role == CourseRole.Teacher
            ? await ExtensionsAsync(cycle, ct) : [];
        return cycle.ToOverview(entries, member, counts, extensions, clock.GetUtcNow());
    }

    private async Task<DeadlineExtension[]> ExtensionsAsync(ReviewCycle cycle, CancellationToken ct)
    {
        var events = await unitOfWork.ReviewCycles.ListExtensionsAsync(cycle.Id, ct);
        return events.Select(item =>
        {
            var change = JsonSerializer.Deserialize<DeadlineEvent>(item.Changes, JsonSerializerOptions.Web)!;
            return new DeadlineExtension(change.Version, change.Stage, change.PreviousDueAt, change.DueAt,
                new UserInfo(item.ActorId!.Value, change.TeacherName), item.Reason!, item.CreatedAt);
        }).Where(change => change.Version <= cycle.Version).OrderBy(change => change.Version).ToArray();
    }

    public EntrySummary Summary(ReviewEntry entry, TeamRoster roster, Role[] roles, ReviewCycle cycle,
        bool hasReadyUpload = false)
    {
        var latest = entry.Versions.Max(v => (int?)v.Number);
        var upload = roles.Contains(Role.Coordinator) && SubmissionRules.CanSubmit(cycle, entry, latest.HasValue)
            && cycle.Course.ClosedAt == null && clock.GetUtcNow() < CycleRules.NextDueAt(cycle);
        var actions = new List<AllowedAction>();
        if (CycleRules.CanViewEntry(roles, cycle.State, entry.ReviewVersionId))
        {
            actions.Add(AllowedAction.ViewEntry);
            if (entry.Versions.Any(v => v.Artifact.State == ArtifactState.Ready && v.Artifact.DeletedAt == null))
                actions.Add(AllowedAction.ViewPdf);
            if (upload)
                actions.Add(AllowedAction.UploadFile);
            if (upload && hasReadyUpload)
                actions.Add(AllowedAction.SubmitVersion);
        }
        if (CycleRules.CanViewReview(roles, cycle.State, entry.ReviewVersionId))
        {
            actions.Add(AllowedAction.ViewReview);
            if (CycleRules.CanCompleteReview(cycle, entry) && clock.GetUtcNow() < cycle.ReviewDueAt)
            {
                actions.Add(AllowedAction.CompleteReview);
                actions.Add(AllowedAction.PublishRemark);
            }
        }
        if (roles.Contains(Role.Teacher) && CycleRules.IsActive(cycle) &&
            clock.GetUtcNow() < CycleRules.NextDueAt(cycle))
            actions.Add(AllowedAction.ReplaceAssignment);
        if (roles.Contains(Role.Teacher) && CycleRules.MissingTarget(cycle, entry) != null)
            actions.Add(AllowedAction.AddException);
        var completed = entry.CompletedAssignment();
        var reviewState = completed?.Completion switch
        {
            { NoRemarks: true } => ReviewState.CompletedWithoutRemarks,
            { } => ReviewState.Completed,
            null when entry.HasException(IssueTarget.Review) => ReviewState.Excluded,
            null when entry.ReviewVersionId.HasValue && cycle.State == CycleState.Cancelled => ReviewState.Cancelled,
            null when entry.ReviewVersionId.HasValue => ReviewState.Open,
            _ => ReviewState.NotStarted
        };
        var assignment = entry.ActiveAssignment();
        var reviewer = assignment?.Reviewer;
        return new EntrySummary(entry.Id, entry.Version, new TeamInfo(entry.TeamId, entry.Team.Name),
            new UserInfo(entry.CoordinatorId, entry.Coordinator.DisplayName),
            reviewer == null ? null : new UserInfo(reviewer.Id, reviewer.DisplayName),
            reviewer == null ? null : roster.TeamOf(reviewer.Id),
            roles.Contains(Role.Teacher) ? assignment?.Reason : null, roles, entry.ReviewVersionId, latest,
            reviewState, entry.Remarks.Count, entry.HasException(IssueTarget.Work),
            completed == null ? null : new UserInfo(completed.ReviewerId, completed.Reviewer.DisplayName),
            actions.ToArray());
    }
}
