using Evento;

namespace Domain.Commands;

/// <summary>The person brings their own key for a model provider (the account page only): the Investor console then thinks with it.</summary>
public class SetModelProviderKey : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    /// <summary>The provider's API key. Named ApiKey so every request log on the platform redacts it.</summary>
    public string ApiKey { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
