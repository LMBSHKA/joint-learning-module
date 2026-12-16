using Application.DTO.Entries;
using Application.Records;

namespace Application.Interfaces.Services;

public interface IEntryService
{
    Task<Entry> GetAsync(Guid entryId, CancellationToken ct);
    Task<VersionFile> OpenFileAsync(Guid versionId, CancellationToken ct);
    Task<Entry> SubmitAsync(Guid entryId, SubmitVersionInput input, Guid key, CancellationToken ct);
}
