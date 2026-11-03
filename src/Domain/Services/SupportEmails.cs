using System.Net;

namespace Domain.Services;

/// <summary>
/// Our answer in the person's inbox: the answer as it was written, lines kept, and where to go on with it. Plain text and HTML,
/// the HTML built from escaped text only; no tracking, no image, one link, the site's own. The subject carries no text anyone typed.
/// </summary>
public static class SupportEmails
{
    public const string Tag = "support-reply";
    public const string Subject = "We answered your message on Windlet";
    public const string From = "Windlet <support@windlet.io>";

    public static EmailMessage Compose(string to, string answer, string siteUrl)
    {
        var said = InvitationEmails.Plain(answer);
        var link = $"{siteUrl.TrimEnd('/')}/accounts";
        var text =
            $"We answered your message on Windlet:\n\n{said}\n\n" +
            $"To answer, sign in and open the speech bubble at the top of the page: {link}\n";
        string E(string s) => WebUtility.HtmlEncode(s);
        var html =
            "<!doctype html><html><body style=\"font-family:system-ui,-apple-system,Segoe UI,sans-serif;line-height:1.5;color:#111\">" +
            "<p>We answered your message on Windlet:</p>" +
            $"<p style=\"color:#333\">{E(said).Replace("\n", "<br>")}</p>" +
            "<p>To answer, sign in and open the speech bubble at the top of the page.</p>" +
            $"<p><a href=\"{E(link)}\" style=\"display:inline-block;padding:10px 18px;background:#111;color:#fff;text-decoration:none;border-radius:8px\">Open Windlet</a></p>" +
            "</body></html>";
        return new EmailMessage(to, Subject, text, html, Tag, From);
    }
}
