using Models.Enums;

namespace Application.DTO.Artifacts;

public sealed record ArtifactInfo(Guid Id, string Filename, int SizeBytes, string MediaType,
    ArtifactState State, string? ErrorCode);
