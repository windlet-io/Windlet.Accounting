using Evento;

namespace Domain.Commands;

/// <summary>The account's own key for a model provider is dropped: the platform's key stands in again.</summary>
public class ClearModelProviderKey : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
