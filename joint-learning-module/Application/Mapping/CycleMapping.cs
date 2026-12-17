using Application.DTO.Cycles;
using Application.DTO.Teams;
using Application.Extensions;
using Application.Rules;
using Models.Entities;
using Models.Enums;

namespace Application.Mapping;

internal static class CycleMapping
{
    internal static CycleRef ToRef(this ReviewCycle cycle) => new(cycle.Id, cycle.State, cycle.Version);

    internal static Deadlines ToDeadlines(this ReviewCycle cycle) =>
        new(cycle.SubmissionDueAt, cycle.ReviewDueAt, cycle.ReworkDueAt);

    internal static Criterion[] ToCriteria(this ReviewCycle cycle) =>
        cycle.Criteria.OrderBy(c => c.Position)
            .Select(c => new Criterion(c.Id, c.Position, c.Title, c.Description)).ToArray();

    internal static Settings ToSettings(this ReviewCycle cycle, EntrySummary[] entries, DateTimeOffset now) =>
        new(cycle.ToRef(), cycle.Course.ToInfo(), cycle.Assignment.ToRef(), cycle.ToDeadlines(),
            cycle.ToCriteria(), entries, CycleRules.Actions(cycle, cycle.Course, CourseRole.Teacher, now));

    internal static Counts ToCounts(this IReadOnlyCollection<ReviewEntry> entries) =>
        new(entries.Count, entries.Count(e => e.Versions.Count > 0),
            entries.Count(e => e.CurrentCompletion() != null),
            entries.Sum(e => e.Remarks.Count), entries.Sum(e => e.Remarks.Count(r => r.IsOpen())),
            entries.Sum(e => e.Remarks.Count(r => r.State == RemarkState.Confirmed)),
            entries.Sum(e => e.Remarks.Count(r => r.State == RemarkState.Rejected)),
            entries.Sum(e => e.Exceptions.Count));

    internal static OpenRemark[] ToOpenRemarks(this IEnumerable<ReviewEntry> entries) =>
        entries.SelectMany(entry => entry.NumberedRemarks().Where(item => item.Remark.IsOpen())
            .Select(item => new OpenRemark(item.Remark.Id, item.Remark.Version, entry.Id,
                new TeamInfo(entry.TeamId, entry.Team.Name), item.Number, item.Remark.State, item.Remark.Problem)))
            .ToArray();

    internal static CycleException[] ToExceptions(this IReadOnlyCollection<ReviewEntry> entries)
    {
        var numbers = entries.Where(e => e.HasException(IssueTarget.Remark))
            .SelectMany(e => e.NumberedRemarks()).ToDictionary(item => item.Remark.Id, item => item.Number);
        return entries.SelectMany(entry => entry.Exceptions, (entry, item) => (entry, item))
            .OrderBy(e => e.item.CreatedAt).ThenBy(e => e.item.Id)
            .Select(e => new CycleException(e.item.TargetType, e.item.TargetId,
                new TeamInfo(e.entry.TeamId, e.entry.Team.Name), e.item.Reason, e.item.CreatedAt, e.entry.Id,
                e.item.RemarkId is Guid id ? numbers[id] : null)).ToArray();
    }

    internal static Cycle ToOverview(this ReviewCycle cycle, EntrySummary[] entries, CourseMembership member, Counts counts,
        DeadlineExtension[] extensions, DateTimeOffset now) =>
        new(cycle.Id, cycle.State, cycle.Version, cycle.Course.ToInfo(), cycle.Assignment.ToRef(),
            cycle.ToDeadlines(), cycle.ToCriteria(), entries, counts,
            CycleRules.NextDueAt(cycle), extensions, CycleRules.Actions(cycle, member.Course, member.Role, now));
}
