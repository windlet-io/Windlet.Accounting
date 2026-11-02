namespace Domain.Services;

/// <summary>
/// The rules for a support message's words and for what the client attaches to it. A message without its moment is a riddle, but
/// the moment is client-supplied text, hostile until proven otherwise, and never worth losing the message over: a key that is not
/// a plain identifier, a value that will not encode, one entry too many, and that ENTRY is dropped while the message goes on.
/// </summary>
public static class SupportMessages
{
    public const int MaxMessage = 4000;
    public const int MaxPage = 300;
    public const int MaxContextEntries = 24;
    public const int MaxContextKey = 40;
    public const int MaxContextValue = 300;
    public const int MaxTrailEntries = 20;
    public const int MaxTrailEntry = 160;
    /// <summary>What an account may leave unanswered: a thread is read by people, and every subscriber of the store reads each event.</summary>
    public const int MaxUnanswered = 20;

    public static string? CleanMessage(string? raw) => InputText.Sanitise(raw, MaxMessage, multiline: true);

    /// <summary>The route they were on. A path, nothing else: what follows it can carry a signed URL, which must never reach the record.</summary>
    public static string CleanPage(string? raw)
    {
        if (raw is null) return string.Empty;
        var cut = raw.IndexOfAny(['?', '#']);
        var page = InputText.Sanitise(cut >= 0 ? raw[..cut] : raw, MaxPage);
        return page is not null && page.StartsWith('/') ? page : string.Empty;
    }

    /// <summary>Facts about the moment, entry by entry; anything unusable is dropped, never raised.</summary>
    public static IDictionary<string, string> CleanContext(IDictionary<string, string>? raw)
    {
        var clean = new Dictionary<string, string>(StringComparer.Ordinal);
        if (raw is null) return clean;
        foreach (var (key, value) in raw)
        {
            if (clean.Count >= MaxContextEntries) break;
            var k = InputText.Sanitise(key, MaxContextKey);
            if (k is null || !IsPlainKey(k) || clean.ContainsKey(k)) continue;
            if (InputText.Sanitise(value, MaxContextValue) is { } v) clean[k] = v;
        }
        return clean;
    }

    /// <summary>What they did just before, oldest first; the same treatment, the same forgiveness.</summary>
    public static IReadOnlyList<string> CleanTrail(IReadOnlyList<string>? raw)
    {
        var clean = new List<string>();
        if (raw is null) return clean;
        foreach (var entry in raw)
        {
            if (clean.Count >= MaxTrailEntries) break;
            if (InputText.Sanitise(entry, MaxTrailEntry) is { } e) clean.Add(e);
        }
        return clean;
    }

    private static bool IsPlainKey(string key) => key.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');
}
