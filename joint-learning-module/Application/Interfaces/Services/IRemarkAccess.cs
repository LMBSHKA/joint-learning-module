using Application.Enums;
using Application.Records;

namespace Application.Interfaces.Services;

public interface IRemarkAccess
{
    Task<VisibleRemark> RequireVisibleAsync(Guid remarkId, bool forUpdate, CancellationToken ct);
    Task<VisibleRemark> RequireDecisionAsync(Guid remarkId, AllowedAction action, int expectedVersion, CancellationToken ct);
    Task<VisibleRemark> RequireAssigneesAsync(Guid remarkId, CancellationToken ct);
}
