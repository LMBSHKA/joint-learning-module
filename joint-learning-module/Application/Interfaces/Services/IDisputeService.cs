using Application.DTO.Remarks;

namespace Application.Interfaces.Services;

public interface IDisputeService
{
    Task<RemarkCard> DisputeAsync(Guid remarkId, DisputeInput input, CancellationToken ct);
    Task<RemarkCard> ResolveAsync(Guid remarkId, ResolveInput input, CancellationToken ct);
}
