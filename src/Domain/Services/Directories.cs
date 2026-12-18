using System.Text.RegularExpressions;

namespace Domain.Services;

/// <summary>The directories a workspace may be entered through (Windlet.Ui#41), and an identity in one as the streams key it.</summary>
public static partial class Directories
{
    /// <summary>The identity, its directory in lower case; null when the provider is not one we know, or a part is missing or not an id.</summary>
    public static (string Provider, string Directory, string Subject)? Named(string? provider, string? directory, string? subject)
    {
        var held = directory?.Trim().ToLowerInvariant() ?? string.Empty;
        return provider is "microsoft" or "google" && DirectoryId().IsMatch(held) && subject is not null && SubjectId().IsMatch(subject)
            ? (provider, held, subject)
            : null;
    }

    [GeneratedRegex(@"^[a-z0-9.-]{1,253}\z")]
    private static partial Regex DirectoryId();

    [GeneratedRegex(@"^\S{1,255}\z")]
    private static partial Regex SubjectId();
}
