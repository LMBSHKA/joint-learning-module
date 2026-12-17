using Application.DTO.Auth;
using Application.Records;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Models.Exceptions;

namespace Review.Api.Authentication;

internal sealed class AccessTokens(IOptions<SigningSettings> settings, TimeProvider clock) : IAccessTokens
{
    private const string Issuer = "joint-learning";
    private const string Audience = "joint-learning-api";
    private readonly SymmetricSecurityKey key = new(Convert.FromBase64String(settings.Value.SigningKey));
    private readonly JsonWebTokenHandler handler = new() { MapInboundClaims = false };

    public AuthResponse Issue(SessionGrant grant)
    {
        var now = clock.GetUtcNow();
        var limit = now.AddMinutes(10);
        var end = grant.ExpiresAt < limit ? grant.ExpiresAt : limit;
        // Rotation can wait for a database lock. JWT timestamps have whole-second precision.
        var expires = DateTimeOffset.FromUnixTimeSeconds(end.ToUnixTimeSeconds());
        if (expires <= now)
            throw DomainException.SessionExpired();
        var token = handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                ["sub"] = grant.Subject, ["sid"] = grant.Id.ToString(), ["jti"] = Guid.NewGuid().ToString()
            }
        });
        return new AuthResponse("Bearer", token, expires);
    }

    public async Task<(Guid SessionId, string Subject)?> ValidateAsync(string token)
    {
        var result = await handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = Issuer, ValidAudience = Audience, IgnoreTrailingSlashWhenValidatingAudience = false,
            ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ClockSkew = TimeSpan.Zero,
            ValidateIssuerSigningKey = true, IssuerSigningKey = key, ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            RequireSignedTokens = true, RequireExpirationTime = true
        });
        if (!result.IsValid || result.ClaimsIdentity.FindFirst("sub")?.Value is not { } subject ||
            !Guid.TryParse(result.ClaimsIdentity.FindFirst("sid")?.Value, out var id))
            return null;
        return (id, subject);
    }
}
