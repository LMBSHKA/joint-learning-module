using Application.Records;
using Models.Enums;

namespace Application.Interfaces.Services;

public interface IRemarkAccess
{
    Task<VisibleRemark> RequireVisibleAsync(Guid remarkId, bool forUpdate, CancellationToken ct);
    Task<VisibleRemark> RequireDecisionAsync(Guid remarkId, RemarkState requiredState, int expectedVersion, CancellationToken ct);
    Task<VisibleRemark> RequireAssigneesAsync(Guid remarkId, CancellationToken ct);
}
