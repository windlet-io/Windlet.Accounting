using Evento;

namespace Domain.Commands;

/// <summary>The workspace is entered through no directory any more: its owner's word, written by the edge from the credential, or an administrator's.</summary>
public class DisconnectDirectory : Command, IWorkspaceCommand
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string DisconnectedBy { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
