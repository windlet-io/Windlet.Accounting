using Evento;

namespace Domain.Commands;

/// <summary>The person drops their key for a model provider: the Investor console has nothing to think with until a new one is set.</summary>
public class ClearModelProviderKey : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
