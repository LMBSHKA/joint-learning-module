using Application.DTO.Remarks;

namespace Application.Interfaces.Services;

public interface IRemarkTaskService
{
    Task<AssigneeOptions> AssigneesAsync(Guid remarkId, CancellationToken ct);
    Task<RemarkCard> AcceptAsync(Guid remarkId, AcceptRemarkInput input, CancellationToken ct);
    Task<RemarkCard> ReassignAsync(Guid remarkId, ReassignInput input, CancellationToken ct);
}
