using Evento;

namespace Domain.Commands;

/// <summary>The owner hands the workspace to a member: they own it from then on, the former owner stays a member.</summary>
public class HandOverWorkspace : Command, IWorkspaceCommand
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string NewOwnerId { get; set; } = string.Empty;
    public string HandedBy { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
