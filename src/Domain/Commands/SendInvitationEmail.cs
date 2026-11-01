using Evento;

namespace Domain.Commands;

/// <summary>The invitation process manager asks for an invitation's email: only the platform's credential sends it, on the workspace's route.</summary>
public class SendInvitationEmail : Command, IWorkspaceCommand
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string InvitationId { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
