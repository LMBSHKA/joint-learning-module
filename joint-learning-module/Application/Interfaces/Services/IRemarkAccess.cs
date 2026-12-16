using Application.Records;

namespace Application.Interfaces.Services;

public interface IRemarkAccess
{
    Task<VisibleRemark> RequireVisibleAsync(Guid remarkId, bool forUpdate, CancellationToken ct);
}
