using Application.DTO.Entries;

namespace Application.Interfaces.Services;

public interface IEntryService
{
    Task<Entry> SubmitAsync(Guid entryId, SubmitVersionInput input, Guid key, CancellationToken ct);
}
