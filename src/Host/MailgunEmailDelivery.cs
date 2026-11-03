using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using Domain.Services;
using Microsoft.Extensions.Logging;

namespace Host;

/// <param name="BaseUrl">https://api.eu.mailgun.net (EU accounts) or https://api.mailgun.net (US).</param>
/// <param name="Domain">The sending domain configured in Mailgun.</param>
/// <param name="From">The sender, on that domain: Windlet &lt;invitations@mg.windlet.io&gt;. A message that names its own goes from that.</param>
public sealed record MailgunOptions(string? BaseUrl, string? Domain, string? From, string? ApiKey)
{
    /// <summary>All four set, and From one address: a malformed sender would come back as the provider's 400, which reads as
    /// "this address is refused for good" and would lock every invitation sent meanwhile out of its email.</summary>
    public bool IsComplete => !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(Domain)
                              && MailAddress.TryCreate(From, out _) && !string.IsNullOrWhiteSpace(ApiKey);
}

/// <summary>
/// The mail provider: Mailgun's HTTPS API (POST {base}/v3/{domain}/messages, basic auth "api:{key}", form fields), open and click
/// tracking OFF, so the one link in an invitation stays the site's own and nobody is profiled. 2xx = sent; 400/413 = THIS message
/// is refused for good; anything else (the account or settings, 429, 5xx, a network failure) is transient: logged, nothing
/// recorded, tried again. The recipient is never logged, nor any provider text that quotes it. The only file of this component
/// that names the provider.
/// </summary>
public sealed class MailgunEmailDelivery(HttpClient http, MailgunOptions options, ILogger<MailgunEmailDelivery> logger) : IEmailDelivery
{
    public EmailDeliveryResult Send(EmailMessage message)
    {
        if (!options.IsComplete)
        {
            logger.LogError("Email ({Tag}) not sent: the mail settings are incomplete (MAILGUN_BASE_URL, MAILGUN_DOMAIN, MAILGUN_API_KEY, and MAILGUN_FROM one address)", message.Tag);
            return EmailDeliveryResult.Transient(0, "mail settings incomplete");
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{options.BaseUrl!.TrimEnd('/')}/v3/{Uri.EscapeDataString(options.Domain!)}/messages");
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"api:{options.ApiKey}")));
        request.Content = new FormUrlEncodedContent(
        [
            new("from", message.From ?? options.From!), new("to", message.To), new("subject", message.Subject), new("text", message.Text), new("html", message.Html),
            new("o:tag", message.Tag), new("o:tracking", "no"), new("o:tracking-clicks", "no"), new("o:tracking-opens", "no")
        ]);
        try
        {
            using var response = http.SendAsync(request).GetAwaiter().GetResult();
            var status = (int)response.StatusCode;
            if (response.IsSuccessStatusCode)
            {
                logger.LogInformation("Email ({Tag}) accepted by the mail provider, HTTP {Status}", message.Tag, status);
                return EmailDeliveryResult.Sent(status);
            }
            var detail = Redact(response.Content.ReadAsStringAsync().GetAwaiter().GetResult(), message.To);
            logger.LogError("Email ({Tag}) not sent: the mail provider answered HTTP {Status}: {Detail}", message.Tag, status, detail);
            return status is 400 or 413 ? EmailDeliveryResult.Rejected(status, detail) : EmailDeliveryResult.Transient(status, detail);
        }
        catch (Exception ex)
        {
            logger.LogError("Email ({Tag}) not sent: the mail provider is unreachable: {Error}", message.Tag, Redact(ex.GetBaseException().Message, message.To));
            return EmailDeliveryResult.Transient(0, "mail provider unreachable");
        }
    }

    /// <summary>Provider text is logged for the why, never with the recipient in it, and bounded.</summary>
    public static string Redact(string? text, string recipient)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var redacted = string.IsNullOrEmpty(recipient) ? text : text.Replace(recipient, "[recipient]", StringComparison.OrdinalIgnoreCase);
        redacted = string.Join(' ', redacted.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));
        return redacted.Length <= 300 ? redacted : redacted[..300] + "…";
    }
}
