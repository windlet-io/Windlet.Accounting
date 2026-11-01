using Evento;

namespace Domain.Commands;

/// <summary>The invited person joins: MemberId and MemberEmail are their own account's, written by the edge.</summary>
public class AcceptInvitation : Command, IWorkspaceCommand
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string InvitationId { get; set; } = string.Empty;
    public string MemberId { get; set; } = string.Empty;
    public string? MemberEmail { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
