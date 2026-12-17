namespace Application.DTO.Auth;

public sealed record AuthResponse(string TokenType, string AccessToken, DateTimeOffset ExpiresAt);
