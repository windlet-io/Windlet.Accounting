using Evento;

namespace Domain.Commands;

/// <summary>Revokes one of the account's agent keys: the agent holding it stops working, and the others stand.</summary>
public class RevokeApiKey : Command
{
    public string TenantId { get; set; } = string.Empty;
    /// <summary>Which key: get-account's id for it. The edge writes the caller's own when an agent ends itself.</summary>
    public string KeyId { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
