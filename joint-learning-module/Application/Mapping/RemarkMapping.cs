using Application.DTO.Cycles;
using Application.DTO.Entries;
using Models.Entities;

namespace Application.Mapping;

internal static class RemarkMapping
{
    internal static RemarkSummary[] ToRemarks(this ReviewEntry entry) =>
        entry.Remarks.OrderBy(r => r.PublishedAt).ThenBy(r => r.Id)
            .Select((r, index) => new RemarkSummary(r.Id, index + 1, r.State,
                new Criterion(r.CriterionId, r.Criterion.Position, r.Criterion.Title, r.Criterion.Description),
                r.Problem, null, null, false)).ToArray();
}
