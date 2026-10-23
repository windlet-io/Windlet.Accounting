using Evento;

namespace Domain.Commands;

/// <summary>Sent by the BEST token endpoint after minting the key: carries the key's SHA-256 hash, never the key.</summary>
public class ClaimRegistration : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string KeyHash { get; set; } = string.Empty;
    public string KeyLabel { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
