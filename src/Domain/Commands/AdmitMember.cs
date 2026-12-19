using Evento;

namespace Domain.Commands;

/// <summary>Someone signed in by the workspace's directory (Windlet.Ui#41). MemberId is their account; every field is what the edge read in the provider's signed token, never a caller's.</summary>
public class AdmitMember : Command, IWorkspaceCommand
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string Directory { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string MemberId { get; set; } = string.Empty;
    public string? MemberEmail { get; set; }
    /// <summary>The workspace takes in only those it invited (its directory.admits setting, read by the edge): without an invitation waiting, nobody new is let in.</summary>
    public bool InvitedOnly { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
