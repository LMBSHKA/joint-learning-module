using Application.DTO.Auth;
using Application.Records;

namespace Review.Api.Authentication;

public interface IAccessTokens
{
    AuthResponse Issue(SessionGrant grant);
    Task<(Guid SessionId, string Subject)?> ValidateAsync(string token);
}
