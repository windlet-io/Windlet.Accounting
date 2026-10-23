namespace Domain.Services;

/// <summary>The one shape check an email gets here: one @, something on both sides, a dot after it, no whitespace. Deliverability is nobody's business on a stream.</summary>
public static class Emails
{
    public const int MaxLength = 256;

    public static bool LooksLikeEmail(string s)
    {
        var at = s.IndexOf('@');
        return at > 0 && at < s.Length - 1 && s.IndexOf('@', at + 1) < 0 && s[(at + 1)..].Contains('.') && !s.Any(char.IsWhiteSpace);
    }

    /// <summary>Sanitised, lowercased and shape-checked, or null: an email is matched to an account whatever its casing.</summary>
    public static string? Normalise(string? raw)
    {
        var email = InputText.Sanitise(raw, MaxLength);
        return email is not null && LooksLikeEmail(email) ? email.ToLowerInvariant() : null;
    }
}
