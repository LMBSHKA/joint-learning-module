using Application.DTO.Auth;
using Application.Records;

namespace Application.Interfaces.Services;

public interface IAuthService
{
    Task<SessionGrant> RegisterAsync(RegisterInput input, CancellationToken ct);
    Task<SessionGrant> LoginAsync(LoginInput input, CancellationToken ct);
    Task<SessionGrant> RefreshAsync(string? token, CancellationToken ct);
    Task LogoutAsync(string? token, CancellationToken ct);
}
