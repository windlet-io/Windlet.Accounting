using Evento;

namespace Domain.Commands;

/// <summary>A member invites a person by email, whether or not they are on Windlet yet. InvitationId, InvitedBy and InvitedByEmail are the edge's.</summary>
public class InviteMember : Command, IWorkspaceCommand
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string InvitationId { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string InvitedBy { get; set; } = string.Empty;
    public string? InvitedByEmail { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
