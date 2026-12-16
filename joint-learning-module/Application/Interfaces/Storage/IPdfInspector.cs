using Models.Entities;
using Models.Enums;

namespace Application.Interfaces.Storage;

public interface IPdfInspector
{
    Task<ArtifactState> InspectAsync(Artifact artifact, CancellationToken ct);
}
