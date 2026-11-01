using Evento;

namespace Domain.Commands;

/// <summary>A member leaves on their own word; the owner, only alone, which closes the workspace.</summary>
public class LeaveWorkspace : Command, IWorkspaceCommand
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string MemberId { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
