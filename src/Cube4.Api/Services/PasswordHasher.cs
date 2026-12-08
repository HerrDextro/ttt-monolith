using System.Security.Cryptography;
using System.Text;

namespace Cube4.Api.Services;

/// <summary>
/// BCrypt hashing. <see cref="DummyHash"/> is computed once and verified against when a username does not
/// exist, so every login attempt costs one full BCrypt verification and timing reveals nothing.
/// </summary>
public static class PasswordHasher
{
    /// <summary>BCrypt ignores everything after the 72nd byte.</summary>
    public const int MaxPasswordBytes = 72;

    private static int _workFactor = 11;
    private static string? _dummyHash;

    /// <summary>Call once at startup, before the first login.</summary>
    public static void Configure(int workFactor)
    {
        _workFactor = Math.Clamp(workFactor, 4, 31);
        _dummyHash = BCrypt.Net.BCrypt.HashPassword(RandomNumberGenerator.GetHexString(32), _workFactor);
    }

    public static string DummyHash =>
        _dummyHash ??= BCrypt.Net.BCrypt.HashPassword(RandomNumberGenerator.GetHexString(32), _workFactor);

    public static int WorkFactor => _workFactor;

    /// <summary>Test hook: how many verifications ran (lets tests check the dummy-hash path without timing).</summary>
    internal static int VerifyCalls;

    public static string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password, _workFactor);

    /// <summary>Constant-time verification; malformed hashes count as a mismatch.</summary>
    public static bool Verify(string password, string hash)
    {
        Interlocked.Increment(ref VerifyCalls);
        try
        {
            return BCrypt.Net.BCrypt.Verify(password, hash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return false;
        }
    }

    public static bool NeedsRehash(string hash)
    {
        try
        {
            return BCrypt.Net.BCrypt.PasswordNeedsRehash(hash, _workFactor);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return true;
        }
    }

    public static int Utf8Length(string s) => Encoding.UTF8.GetByteCount(s);
}
