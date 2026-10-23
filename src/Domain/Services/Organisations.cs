namespace Domain.Services;

/// <summary>
/// An organisation's id is minted by the platform, never a Hanko id and never an id the caller chose: a UUID, written in
/// lower case, which is the stream's key. The name is what its people read.
/// </summary>
public static class Organisations
{
    public const int NameMaxLength = 80;

    /// <summary>True for a non-empty UUID written the one way the platform writes it: lower case, hyphenated.</summary>
    public static bool IsCanonicalId(string? s) =>
        s is not null && Guid.TryParseExact(s, "D", out var id) && id != Guid.Empty && string.Equals(s, id.ToString("D"), StringComparison.Ordinal);

    /// <summary>The canonical form of an id the edge minted, or null when it is not a UUID at all.</summary>
    public static string? CanonicalId(string? s) =>
        s is not null && Guid.TryParse(s.Trim(), out var id) && id != Guid.Empty ? id.ToString("D") : null;
}
