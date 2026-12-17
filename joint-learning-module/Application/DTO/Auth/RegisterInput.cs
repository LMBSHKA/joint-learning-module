namespace Application.DTO.Auth;

public sealed record RegisterInput(string Email, string Password, string DisplayName);
