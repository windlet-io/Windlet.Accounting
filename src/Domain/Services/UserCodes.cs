using System.Security.Cryptography;

namespace Domain.Services;

/// <summary>
/// The short code a human types to approve an agent (RFC 8628 user_code). MUST match the API's
/// Services/UserCode.cs: same alphabet (no vowels, no look-alike glyphs — 0/O, 1/I/L, 5/S, 8/B, 2/Z
/// resolved by dropping one of each pair), 8 symbols, stored normalised (upper case, no separator).
/// 22^8 ≈ 5.5e10 codes against a handful of live 15-minute registrations: a collision is not a path.
/// </summary>
public static class UserCodes
{
    public const string Alphabet = "CDFGHJKMNPQRTVWXY34679";
    public const int Length = 8;

    public static string Mint()
    {
        Span<char> chars = stackalloc char[Length];
        for (var i = 0; i < Length; i++)
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return new string(chars);
    }

    /// <summary>"cdfg-hjkm", "CDFGHJKM" and "CDFG HJKM" all normalise to "CDFGHJKM".</summary>
    public static string Normalize(string? raw) =>
        new((raw ?? string.Empty).ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());

    public static bool IsValid(string? raw)
    {
        var n = Normalize(raw);
        return n.Length == Length && n.All(Alphabet.Contains);
    }
}
