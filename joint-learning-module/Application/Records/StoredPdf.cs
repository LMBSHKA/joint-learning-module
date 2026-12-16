namespace Application.Records;

public sealed record StoredPdf(Guid Key, int SizeBytes, string Sha256);
