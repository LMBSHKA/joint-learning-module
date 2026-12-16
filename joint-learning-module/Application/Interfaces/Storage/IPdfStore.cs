using Application.Records;
using Models.Entities;

namespace Application.Interfaces.Storage;

public interface IPdfStore
{
    Task<StoredPdf> SaveAsync(Stream source, CancellationToken ct);
    Task<Stream> OpenVerifiedAsync(Artifact artifact, CancellationToken ct);
    void Delete(Guid key);
}
