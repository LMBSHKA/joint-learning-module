using Application.DTO.Cycles;
using Application.Enums;
using Application.Teams;
using Models.Entities;

namespace Application.Interfaces.Services;

public interface ICycleViews
{
    Task<Settings> SettingsAsync(ReviewCycle cycle, CancellationToken ct);
    Task<Cycle> OverviewAsync(ReviewCycle cycle, EntrySummary[] entries, CourseMembership member, Counts counts,
        CancellationToken ct);
    EntrySummary Summary(ReviewEntry entry, TeamRoster roster, Role[] roles, ReviewCycle cycle,
        bool hasReadyUpload = false);
}
