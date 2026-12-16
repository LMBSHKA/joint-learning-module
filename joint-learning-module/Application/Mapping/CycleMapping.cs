using Application.DTO.Cycles;
using Application.Enums;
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

    internal static Settings ToSettings(this ReviewCycle cycle, EntrySummary[] entries) =>
        new(cycle.ToRef(), cycle.Course.ToInfo(), cycle.Assignment.ToRef(), cycle.ToDeadlines(),
            cycle.ToCriteria(), entries, CycleRules.Actions(cycle.State, cycle.Course, CourseRole.Teacher));

    internal static Cycle ToOverview(this ReviewCycle cycle, EntrySummary[] entries, CourseMembership member) =>
        new(cycle.Id, cycle.State, cycle.Version, cycle.Course.ToInfo(), cycle.Assignment.ToRef(),
            cycle.ToDeadlines(), cycle.ToCriteria(), entries,
            new Counts(entries.Length, entries.Count(e => e.LatestVersionNumber.HasValue),
                entries.Count(e => e.ReviewState is ReviewState.Completed or ReviewState.CompletedWithoutRemarks)),
            CycleRules.NextDueAt(cycle), CycleRules.Actions(cycle.State, member.Course, member.Role));
}
