using Evento;

namespace Domain.Commands;

/// <summary>The human approves an agent's registration for THEIR account (TenantId is bound to the signed-in user by the API host).</summary>
public class ApproveRegistration : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string UserCode { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
