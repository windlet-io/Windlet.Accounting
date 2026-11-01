using Evento;

namespace Domain.Commands;

/// <summary>A person opens a workspace: a tenant of its own, with a name and the person as its owner. CorrelationId is the workspace's id,
/// minted by the platform at the edge (lower case, never a Hanko id and never chosen by the caller); TenantId is the creator's
/// own account, bound by the edge to their credential, and OwnerEmail is that account's, written there too.</summary>
public class CreateWorkspace : Command, IWorkspaceCommand
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? OwnerEmail { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
