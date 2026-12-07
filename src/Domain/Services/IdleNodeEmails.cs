using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Domain.Commands;

namespace Domain.Services;

/// <summary>
/// The email that tells someone who runs an account's machines that one sits idle (Windlet.Ui#204): which node, since when, that a rented
/// machine is charged by its provider until it is deleted, and what to do. Plain text and HTML, the HTML built from escaped text only;
/// no tracking, no image, one link, the site's own. The subject carries nothing a person typed.
/// </summary>
public static partial class IdleNodeEmails
{
    public const string Tag = "idle-node";
    public const string Subject = "A machine of yours on Windlet has nothing to run";
    public const string From = "Windlet <support@windlet.io>";

    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]{0,63}\z")]
    private static partial Regex NodeName();

    /// <summary>Whether the command names a node and a stretch that can be told: a name as nodes are named, and a since that is set and not after the command.</summary>
    public static bool Tellable(SendIdleNodeEmail cmd, DateTime now) =>
        NodeName().IsMatch(cmd.Node ?? string.Empty) && cmd.Since != default && cmd.Since.ToUniversalTime() <= now;

    /// <summary>What makes an email of one stretch to one person the same email: the node, when the stretch began, to the second, and who.</summary>
    public static string KeyOf(string node, DateTime since, string memberId) =>
        $"{node}|{since.ToUniversalTime():yyyy-MM-ddTHH:mm:ssZ}|{memberId}";

    public static EmailMessage Compose(string to, string node, string? workspaceName, DateTime since, string siteUrl)
    {
        var where = string.IsNullOrWhiteSpace(workspaceName) ? "your account" : $"the workspace {InvitationEmails.Plain(workspaceName.Trim())}";
        var when = since.ToUniversalTime().ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture) + " UTC";
        var link = $"{siteUrl.TrimEnd('/')}/accounts";
        var text =
            $"The node {node} in {where} has been open with nothing to run since {when}.\n\n" +
            "If it is a machine you rent, its provider charges for it until the machine is deleted, whether a job runs or not.\n\n" +
            "To give it back, ask your agent: it closes and retires the node on Windlet, then deletes the machine at the provider. " +
            "If it is a machine you keep on, there is nothing to do.\n\n" +
            $"Your nodes are under Nodes: {link}\n";
        string E(string s) => WebUtility.HtmlEncode(s);
        var html =
            "<!doctype html><html><body style=\"font-family:system-ui,-apple-system,Segoe UI,sans-serif;line-height:1.5;color:#111\">" +
            $"<p>The node <strong>{E(node)}</strong> in {E(where)} has been open with nothing to run since {E(when)}.</p>" +
            "<p>If it is a machine you rent, its provider charges for it until the machine is deleted, whether a job runs or not.</p>" +
            "<p>To give it back, ask your agent: it closes and retires the node on Windlet, then deletes the machine at the provider. If it is a machine you keep on, there is nothing to do.</p>" +
            $"<p><a href=\"{E(link)}\" style=\"display:inline-block;padding:10px 18px;background:#111;color:#fff;text-decoration:none;border-radius:8px\">Open Windlet</a></p>" +
            "</body></html>";
        return new EmailMessage(to, Subject, text, html, Tag, From);
    }
}
