namespace Application.Records;

public sealed record SessionGrant(Guid Id, string Subject, string RefreshToken, DateTimeOffset ExpiresAt);
