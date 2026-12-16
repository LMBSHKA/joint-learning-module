using Application.DTO.Remarks;

namespace Application.Interfaces.Services;

public interface ICorrectionService
{
    Task<SubmittedAttempt> SubmitAsync(Guid remarkId, SubmitAttemptInput input, Guid key, CancellationToken ct);
    Task<RemarkCard> ConfirmAsync(Guid remarkId, Guid attemptId, ConfirmAttemptInput input, CancellationToken ct);
    Task<RemarkCard> ReturnAsync(Guid remarkId, Guid attemptId, ReturnAttemptInput input, CancellationToken ct);
}
