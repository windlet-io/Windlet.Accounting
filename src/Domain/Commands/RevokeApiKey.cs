using Evento;

namespace Domain.Commands;

/// <summary>Revokes the account's agent key: the agent holding it stops working, and the account keeps going with no key until the next one is minted.</summary>
public class RevokeApiKey : Command
{
    public string TenantId { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
