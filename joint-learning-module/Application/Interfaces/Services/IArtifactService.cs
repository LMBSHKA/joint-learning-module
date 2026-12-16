using Application.DTO.Artifacts;

namespace Application.Interfaces.Services;

public interface IArtifactService
{
    Task<ArtifactInfo> UploadAsync(Guid entryId, Stream stream, string name, string mediaType,
        long length, CancellationToken ct);
}
