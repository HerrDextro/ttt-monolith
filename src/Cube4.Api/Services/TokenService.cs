using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Cube4.Api.Options;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Cube4.Api.Services;

/// <summary>Singleton holding the JWT signing key, loaded once from CUBE4_JWT_KEY.</summary>
public sealed class JwtKey
{
    public JwtKey(IConfiguration config, ILogger<JwtKey> logger)
    {
        var raw = config["CUBE4_JWT_KEY"];
        byte[] bytes;
        if (string.IsNullOrWhiteSpace(raw))
        {
            bytes = RandomNumberGenerator.GetBytes(32);
            logger.LogWarning("CUBE4_JWT_KEY is not set. Using a random key: every login ends when the server restarts.");
        }
        else
        {
            bytes = Encoding.UTF8.GetBytes(raw);
            if (bytes.Length < 32) throw new InvalidOperationException("CUBE4_JWT_KEY must be at least 32 bytes.");
        }
        Key = new SymmetricSecurityKey(bytes);
    }

    public SymmetricSecurityKey Key { get; }
}

public static class Claims
{
    public const string Subject = "sub";
    public const string Name = "name";

    public static long UserId(this ClaimsPrincipal user) =>
        long.TryParse(user.FindFirstValue(Subject), out var id) ? id : 0;

    public static string Username(this ClaimsPrincipal user) => user.FindFirstValue(Name) ?? "";
}

/// <summary>Tokens use wall-clock time (validation does too), never the game clock.</summary>
public sealed class TokenService(JwtKey key, IOptions<AuthOptions> options)
{
    private static readonly JsonWebTokenHandler Handler = new();

    public (string Token, DateTimeOffset ExpiresAt) Issue(long userId, string username)
    {
        var now = DateTimeOffset.UtcNow;
        var expires = now.AddHours(options.Value.TokenHours);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = options.Value.Issuer,
            Audience = options.Value.Issuer,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            Subject = new ClaimsIdentity([
                new Claim(Claims.Subject, userId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                new Claim(Claims.Name, username),
            ]),
            SigningCredentials = new SigningCredentials(key.Key, SecurityAlgorithms.HmacSha256),
        };
        return (Handler.CreateToken(descriptor), expires);
    }
}
