namespace Models;

public enum ArtifactState { Checking, Ready, Quarantined, Failed }

public class Artifact : IVersioned
{
    public const int MaxSize = 20 * 1024 * 1024;
    public const string PdfMediaType = "application/pdf";

    public Guid Id { get; set; }
    public Guid CourseId { get; set; }
    public Guid OwnerId { get; set; }
    public Guid ReviewEntryId { get; set; }
    public required string Filename { get; set; }
    public required string ObjectKey { get; set; }
    public required string Sha256 { get; set; }
    public int SizeBytes { get; set; }
    public string MediaType { get; set; } = PdfMediaType;
    public ArtifactState State { get; set; } = ArtifactState.Checking;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public int Version { get; set; } = 1;
}
