namespace Application.DTO.Entries;

public sealed record SubmitVersionInput(int ExpectedVersion, Guid ArtifactId);
