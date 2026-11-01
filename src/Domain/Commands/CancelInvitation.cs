using Evento;

namespace Domain.Commands;

/// <summary>A member withdraws an invitation that is still waiting.</summary>
public class CancelInvitation : Command, IWorkspaceCommand
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string InvitationId { get; set; } = string.Empty;
    public string CancelledBy { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
