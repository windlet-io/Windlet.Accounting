using Evento;

namespace Domain.Commands;

/// <summary>The owner sets a member's role: admin or member. The owner's own role changes only by handing the workspace over.</summary>
public class SetMemberRole : Command, IWorkspaceCommand
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string MemberId { get; set; } = string.Empty;
    public string RoleId { get; set; } = string.Empty;
    public string SetBy { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
