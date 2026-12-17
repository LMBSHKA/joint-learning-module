using Application.DTO.Cycles;

namespace Application.Interfaces.Services;

public interface ICycleEvents
{
    Task<CycleHistory> HistoryAsync(Guid cycleId, Guid? entryId, Guid? remarkId, CancellationToken ct);
    Task<CycleNotifications> NotificationsAsync(Guid cycleId, CancellationToken ct);
}
