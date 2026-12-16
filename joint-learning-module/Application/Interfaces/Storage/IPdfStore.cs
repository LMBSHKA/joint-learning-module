using Application.Records;

namespace Application.Interfaces.Storage;

public interface IPdfStore
{
    Task<StoredPdf> SaveAsync(Stream source, CancellationToken ct);
    void Delete(Guid key);
}
