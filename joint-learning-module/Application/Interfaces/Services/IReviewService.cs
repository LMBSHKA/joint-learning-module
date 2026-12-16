using Application.DTO.Entries;

namespace Application.Interfaces.Services;

public interface IReviewService
{
    Task<Review> GetAsync(Guid entryId, CancellationToken ct);
    Task<Review> CompleteAsync(Guid entryId, CompleteReviewInput input, CancellationToken ct);
}
