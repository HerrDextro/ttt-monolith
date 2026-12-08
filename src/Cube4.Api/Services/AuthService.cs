using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Cube4.Api.Dtos;
using Cube4.Api.Persistence;

namespace Cube4.Api.Services;

public sealed partial class AuthService(UserRepository users, TokenService tokens, LoginThrottle throttle, TimeProvider time)
{
    [GeneratedRegex("^[A-Za-z0-9_-]{3,20}$")]
    private static partial Regex UsernamePattern();

    public static string Normalize(string username) => username.Trim().ToLowerInvariant();

    public async Task<Outcome<AuthResponse>> RegisterAsync(RegisterRequest req)
    {
        var username = req.Username?.Trim() ?? "";
        if (username.Length == 0) return Failure.BadRequest("username_required", "Enter a username.");
        if (!UsernamePattern().IsMatch(username))
            return Failure.BadRequest("username_invalid", "Usernames are 3–20 characters of letters, digits, _ and -.");
        if (string.IsNullOrEmpty(req.Password)) return Failure.BadRequest("password_required", "Enter a password.");
        if (req.Password.Length < 8 || req.Password.Length > 64 ||
            PasswordHasher.Utf8Length(req.Password) > PasswordHasher.MaxPasswordBytes)
            return Failure.BadRequest("password_invalid", "Passwords are 8–64 characters (at most 72 bytes).");

        var hash = PasswordHasher.Hash(req.Password);
        var id = await users.CreateAsync(username, Normalize(username), hash, time.GetUtcNow());
        if (id is null) return Failure.Conflict("username_taken", "That username is taken.");
        return Issue(id.Value, username);
    }

    /// <summary>
    /// Constant-time login: the request shape is checked first (same reply for every username), then exactly one
    /// BCrypt verification runs, against the dummy hash when the user does not exist.
    /// </summary>
    public async Task<Outcome<AuthResponse>> LoginAsync(LoginRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Username)) return Failure.BadRequest("username_required", "Enter your username.");
        if (string.IsNullOrEmpty(req.Password)) return Failure.BadRequest("password_required", "Enter your password.");

        var norm = Normalize(req.Username);
        if (!throttle.TryAttempt(norm))
            return Failure.TooMany("too_many_attempts", "Too many login attempts. Try again later.");

        var user = await users.FindByNormalizedNameAsync(norm);
        var matched = PasswordHasher.Verify(req.Password, user?.PasswordHash ?? PasswordHasher.DummyHash);
        if (user is null || !matched)
            return Failure.Unauthorized("invalid_credentials", "Username or password is incorrect.");

        if (PasswordHasher.NeedsRehash(user.PasswordHash))
            await users.UpdatePasswordHashAsync(user.Id, PasswordHasher.Hash(req.Password));

        return Issue(user.Id, user.Username);
    }

    private AuthResponse Issue(long id, string username)
    {
        var (token, expires) = tokens.Issue(id, username);
        return new AuthResponse(token, expires, new UserDto(id, username));
    }
}

/// <summary>Singleton: at most 10 login attempts per username per hour (per-IP limits are in the rate limiter).</summary>
public sealed class LoginThrottle(TimeProvider time)
{
    private const int Limit = 10;
    private static readonly TimeSpan Window = TimeSpan.FromHours(1);
    private readonly ConcurrentDictionary<string, (int Count, DateTimeOffset Start)> _attempts = new();

    public bool TryAttempt(string normalizedUsername)
    {
        var now = time.GetUtcNow();
        if (_attempts.Count > 10_000)
        {
            foreach (var (k, v) in _attempts)
            {
                if (now - v.Start > Window) _attempts.TryRemove(k, out _);
            }
        }
        var entry = _attempts.AddOrUpdate(normalizedUsername,
            _ => (1, now),
            (_, v) => now - v.Start > Window ? (1, now) : (v.Count + 1, v.Start));
        return entry.Count <= Limit;
    }
}
