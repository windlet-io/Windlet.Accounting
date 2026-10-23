using System.Text.RegularExpressions;

namespace Domain.Services;

/// <summary>
/// The model providers an account may bring its own key for (2026-09-28): the Investor console on the page thinks with
/// the person's own key. The account keeps ONE key per provider, ENCRYPTED like a broker's; the Api decrypts it at the
/// point of use and never serves it. The catalogue of providers (name, what it is used for) is the Api's; here a provider
/// is a slug, so a provider added there needs no change here.
/// </summary>
public static partial class ModelProviders
{
    public const int KeyMaxLength = 512;
    /// <summary>What the account page shows of a key: its last four characters, never more.</summary>
    public const int HintLength = 4;

    [GeneratedRegex("^[a-z][a-z0-9-]{1,31}$")]
    public static partial Regex ProviderPattern();

    public static string? ValidProvider(string? id) => id?.Trim().ToLowerInvariant() is { } v && ProviderPattern().IsMatch(v) ? v : null;

    /// <summary>A key is one line of printable text; anything else is no key.</summary>
    public static string? ValidKey(string? key) => InputText.Sanitise(key, KeyMaxLength) is { } k && !k.Any(char.IsWhiteSpace) ? k : null;

    public static string HintOf(string key) => key.Length <= HintLength ? key : key[^HintLength..];
}
