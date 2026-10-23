using Microsoft.Extensions.Configuration;

namespace Adapter;

public class Settings
{
    [ConfigurationKeyName("API_LINK")]
    public string Api_Link { get; set; }
    [ConfigurationKeyName("API_TOKEN")]
    public string Api_Token { get; set; }
    [ConfigurationKeyName("EVENTSTORE_LINK")]
    public string EventStore_Link { get; set; }
    [ConfigurationKeyName("EVENTSTORE_CERTIFICATE")]
    public string EventStore_Certificate { get; set; }
    [ConfigurationKeyName("EVENTSTORE_CERTIFICATEPRIVATEKEY")]
    public string EventStore_CertificatePrivateKey { get; set; }
    [ConfigurationKeyName("BUS_LINK")]
    public string BUS_LINK { get; set; }
    [ConfigurationKeyName("QUEUE_NAME")]
    public string QueueName { get; set; } = "sbq-accounting";
    [ConfigurationKeyName("EVENT_CATEGORY")]
    public string EventCategory { get; set; } = "Accounting";
    [ConfigurationKeyName("CLOUD_REQUEST_SOURCE")]
    public string CloudRequestSource { get; set; } = "accounting";
    /// <summary>How long an agent's registration stays approvable (mirrors the API's Onboarding:RegistrationTtlMinutes).</summary>
    [ConfigurationKeyName("REGISTRATION_TTL_MINUTES")]
    public int RegistrationTtlMinutes { get; set; } = 15;
    /// <summary>32 bytes, base64: encrypts a model provider's key on the stream (2026-09-28). The SAME value DotQuant.Trading encrypts
    /// broker keys with and the Api decrypts with (trading-secret). Empty = set-model-provider-key is logged and dropped, nothing else changes.</summary>
    [ConfigurationKeyName("ENCRYPTION_KEY")]
    public string EncryptionKey { get; set; } = string.Empty;
}