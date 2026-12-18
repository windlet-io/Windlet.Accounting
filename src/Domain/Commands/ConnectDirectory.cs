using Evento;

namespace Domain.Commands;

/// <summary>The owner signed in to their company's directory to connect it (Windlet.Ui#41). Every field is what the edge read in the provider's signed token, never a caller's.</summary>
public class ConnectDirectory : Command, IWorkspaceCommand
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string Directory { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string ConnectedBy { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
