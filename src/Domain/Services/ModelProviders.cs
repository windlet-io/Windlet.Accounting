namespace Domain.Services;

/// <summary>
/// The model providers an account may bring its own key for. The account keeps one key per provider, encrypted; only the edge,
/// which runs the Console, reads it back. The edge's schema says which providers there are and refuses in words first.
/// </summary>
public static class ModelProviders
{
    public const string OpenAi = "openai";
    /// <summary>No provider's key is shorter, and a shorter one would show too much of itself in its last four characters.</summary>
    public const int KeyMinLength = 20;
    public const int KeyMaxLength = 512;
    /// <summary>What the account page shows of a key: its last four characters, never more.</summary>
    public const int HintLength = 4;

    public static string? ValidProvider(string? id) => string.Equals(id, OpenAi, StringComparison.Ordinal) ? id : null;

    /// <summary>A key is one line of printable text; anything else is no key.</summary>
    public static string? ValidKey(string? key) =>
        key is { Length: >= KeyMinLength and <= KeyMaxLength } && InputText.Sanitise(key, KeyMaxLength) == key && !key.Any(char.IsWhiteSpace) ? key : null;

    public static string HintOf(string key) => key[^HintLength..];
}
