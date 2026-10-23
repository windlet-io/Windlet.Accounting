using Evento;

namespace Domain.Commands;

/// <summary>An administrator approves their agent: AdminId is the approver (the edge sets it from their session), UserCode the code the agent showed them.</summary>
public class ApproveAdminRegistration : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string AdminId { get; set; } = string.Empty;
    public string? AdminEmail { get; set; }
    public string UserCode { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
