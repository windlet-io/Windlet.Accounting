using System.Text.RegularExpressions;

namespace Domain.Services;

/// <summary>
/// What an account says of one of its models (Windlet.Ui#276): a model is a folder of its storage, an account-relative prefix ending in /, and
/// its anchor the upload or order it was stored by, so a folder stored again is another model that holds none of it.
/// </summary>
public static partial class ModelFacts
{
    public const string OrdersPrefix = "orders/";
    public const int ModelMaxLength = 1100;
    public const int AnchorMaxLength = 64;
    public const int TagMaxLength = 32;
    public const int TagsMost = 16;

    /// <summary>The tag that hides a model (Windlet.Ui#276): it does not count toward <see cref="TagsMost"/>, so any model can be hidden.</summary>
    public const string HiddenTag = "hidden";
    public const int NameMaxLength = 80;

    [GeneratedRegex(@"\A[a-z0-9._-]{1,32}\z")]
    private static partial Regex TagPattern();

    public static bool IsTag(string? tag) => tag is not null && TagPattern().IsMatch(tag);

    public static bool IsModel(string? model) =>
        model is { Length: > 1 and <= ModelMaxLength } && model.EndsWith('/') && !model.StartsWith('/') && !model.Contains('\\') && !model.Any(char.IsControl)
        && model[..^1].Split('/').All(segment => segment is not ("" or "." or ".."));

    public static bool IsAnchor(string? anchor) => anchor is { Length: > 0 and <= AnchorMaxLength } && !anchor.Any(char.IsControl) && anchor.Trim() == anchor;
}
