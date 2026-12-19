using System.Net;

namespace Domain.Services;

/// <summary>One email: the one recipient (personal data: never logged), what it says, and a provider tag for its kind.</summary>
public sealed record EmailMessage(string To, string Subject, string Text, string Html, string Tag, string? From = null);

public enum EmailDeliveryOutcome
{
    /// <summary>The provider accepted it for delivery.</summary>
    Sent,
    /// <summary>The provider refused THIS message (an unusable address, a malformed request): sending it again would be refused again.</summary>
    Rejected,
    /// <summary>Nothing was decided (unreachable, rate-limited, our own settings wrong): nothing is recorded, and it is tried again.</summary>
    Transient
}

public sealed record EmailDeliveryResult(EmailDeliveryOutcome Outcome, int StatusCode, string? Error)
{
    public static EmailDeliveryResult Sent(int statusCode) => new(EmailDeliveryOutcome.Sent, statusCode, null);
    public static EmailDeliveryResult Rejected(int statusCode, string error) => new(EmailDeliveryOutcome.Rejected, statusCode, error);
    public static EmailDeliveryResult Transient(int statusCode, string error) => new(EmailDeliveryOutcome.Transient, statusCode, error);
}

/// <summary>
/// The platform's mail provider, behind the one interface this component owns: the provider's file is the Host's alone. Called
/// by the Worker, never by an aggregate (aggregates do no I/O): the aggregate says what to send and records what came of it.
/// </summary>
public interface IEmailDelivery
{
    EmailDeliveryResult Send(EmailMessage message);
}

/// <summary>
/// The invitation to a workspace, as the invited person reads it: who invited them, to what, how to join, until when, and that
/// nothing happens unless they do. Plain text and HTML, the HTML built from escaped text only; no tracking, no image, one link,
/// the site's own.
/// </summary>
public static class InvitationEmails
{
    public const string Tag = "workspace-invitation";

    public static EmailMessage Compose(string to, string workspaceName, string? inviterEmail, DateTime expiresAt, string siteUrl, string? directoryProvider = null)
    {
        workspaceName = Plain(workspaceName);
        var who = string.IsNullOrWhiteSpace(inviterEmail) ? "Someone" : Plain(inviterEmail.Trim());
        var link = $"{siteUrl.TrimEnd('/')}/accounts";
        var until = expiresAt.ToUniversalTime().ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        // A workspace entered through its company's directory opens to that sign-in alone, which takes the invitation up by itself. It makes
        // a new account of someone not signed in, so whoever has one at this address accepts with it first.
        var company = directoryProvider is null ? null : directoryProvider == "google" ? "Google" : "Microsoft";
        // The subject carries no text a person typed: a workspace's name is free text, and the inbox line is where a lure works.
        var subject = $"{who} invited you to a workspace on Windlet";
        const string about = "Windlet, where people and their agents run jobs on GPUs";
        var text =
            $"{who} invited you to work with them in \"{workspaceName}\" on {about}.\n\n" +
            (company is null
                ? $"To join, sign in at {link} with this address ({to}) and accept the invitation. If you have no Windlet account yet, signing in makes one.\n\n"
                : $"To join, open {link}, choose Sign in with {company} and use your company account ({to}). If you already have a Windlet account with this address, sign in to it as you always do and accept the invitation there instead.\n\n") +
            $"The invitation waits until {until}. If you were not expecting it, ignore this email: nothing happens unless you join.\n";
        string E(string s) => WebUtility.HtmlEncode(s);
        var html =
            "<!doctype html><html><body style=\"font-family:system-ui,-apple-system,Segoe UI,sans-serif;line-height:1.5;color:#111\">" +
            $"<p><strong>{E(who)}</strong> invited you to work with them in <strong>{E(workspaceName)}</strong> on {E(about)}.</p>" +
            (company is null
                ? $"<p>To join, sign in with this address ({E(to)}) and accept the invitation. If you have no Windlet account yet, signing in makes one.</p>"
                : $"<p>To join, choose Sign in with {company} and use your company account ({E(to)}). If you already have a Windlet account with this address, sign in to it as you always do and accept the invitation there instead.</p>") +
            $"<p><a href=\"{E(link)}\" style=\"display:inline-block;padding:10px 18px;background:#111;color:#fff;text-decoration:none;border-radius:8px\">Open Windlet</a></p>" +
            $"<p style=\"color:#555\">The invitation waits until {E(until)}. If you were not expecting it, ignore this email: nothing happens unless you join.</p>" +
            "</body></html>";
        return new EmailMessage(to, subject, text, html, Tag);
    }

    /// <summary>
    /// What a person wrote, without the bidirectional-text controls (U+061C, U+200E/F, U+202A-E, U+2066-9): in an email they
    /// can make a name read as something else. Other format characters stay (an emoji's joiner is one).
    /// </summary>
    public static string Plain(string text) =>
        new(text.Where(c => c is not ('\u061C' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069'))).ToArray());
}
