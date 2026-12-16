using Application.DTO.Remarks;

namespace Application.Interfaces.Services;

public interface IRemarkService
{
    Task<RemarkCard> PublishAsync(Guid entryId, PublishRemarkInput input, Guid key, CancellationToken ct);
    Task<RemarkCard> GetAsync(Guid remarkId, CancellationToken ct);
    Task<RemarkCard> ClarifyAsync(Guid remarkId, ClarificationInput input, CancellationToken ct);
    Task<RemarkCard> WithdrawAsync(Guid remarkId, WithdrawInput input, CancellationToken ct);
}
