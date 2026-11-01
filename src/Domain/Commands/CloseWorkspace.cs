using Evento;

namespace Domain.Commands;

/// <summary>The owner closes the workspace for good: its account closes with it.</summary>
public class CloseWorkspace : Command, IWorkspaceCommand
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string ClosedBy { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
