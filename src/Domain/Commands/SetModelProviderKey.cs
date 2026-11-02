using Evento;

namespace Domain.Commands;

/// <summary>
/// The account's own key for a model provider, which the Console then runs on in place of the platform's. Sent by its person or
/// its agent on its own lane. The key travels in this command alone: the event holds it encrypted, with its last four characters.
/// </summary>
public class SetModelProviderKey : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string ProviderKey { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
