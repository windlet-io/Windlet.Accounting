using Microsoft.Extensions.Configuration;

namespace Adapter;

/// <summary>
/// What the host needs, from the environment or from the Development placeholders in appsettings.Development.json: never a
/// value committed for production. The keys are the environment variables' names.
/// </summary>
public class Settings
{
    [ConfigurationKeyName("EVENTSTORE_LINK")]
    public string EventStore_Link { get; set; } = string.Empty;
    [ConfigurationKeyName("EVENTSTORE_CERTIFICATE")]
    public string EventStore_Certificate { get; set; } = string.Empty;
    [ConfigurationKeyName("EVENTSTORE_CERTIFICATEPRIVATEKEY")]
    public string EventStore_CertificatePrivateKey { get; set; } = string.Empty;
    [ConfigurationKeyName("BUS_LINK")]
    public string BUS_LINK { get; set; } = string.Empty;
    [ConfigurationKeyName("QUEUE_NAME")]
    public string QueueName { get; set; } = "sbq-windlet-accounting";
    [ConfigurationKeyName("EVENT_CATEGORY")]
    public string EventCategory { get; set; } = "WindletAccounting";
    [ConfigurationKeyName("CLOUD_REQUEST_SOURCE")]
    public string CloudRequestSource { get; set; } = "accounting";
    /// <summary>How long an agent's registration stays approvable (mirrors the API's Onboarding:RegistrationTtlMinutes).</summary>
    [ConfigurationKeyName("REGISTRATION_TTL_MINUTES")]
    public int RegistrationTtlMinutes { get; set; } = 15;
    // The mail provider: an invitation to a workspace is emailed. Without the key nothing is sent (logged).
    [ConfigurationKeyName("MAILGUN_BASE_URL")]
    public string MailgunBaseUrl { get; set; } = "https://api.eu.mailgun.net";
    [ConfigurationKeyName("MAILGUN_DOMAIN")]
    public string MailgunDomain { get; set; } = string.Empty;
    [ConfigurationKeyName("MAILGUN_FROM")]
    public string MailgunFrom { get; set; } = string.Empty;
    [ConfigurationKeyName("MAILGUN_API_KEY")]
    public string MailgunApiKey { get; set; } = string.Empty;
    /// <summary>The payment provider's restricted key for what this component calls: refunds. Without it no refund is asked for (logged).</summary>
    [ConfigurationKeyName("PAYMENTS_API_KEY")]
    public string PaymentsApiKey { get; set; } = string.Empty;
    /// <summary>Encrypts a person's model key (32 bytes, base64), the same value Windlet.Api reads it back with. Without it no such key is recorded (logged).</summary>
    [ConfigurationKeyName("ENCRYPTION_KEY")]
    public string EncryptionKey { get; set; } = string.Empty;
    /// <summary>The site an email links to.</summary>
    [ConfigurationKeyName("PUBLIC_APP_URL")]
    public string PublicAppUrl { get; set; } = "https://windlet.io";
}
