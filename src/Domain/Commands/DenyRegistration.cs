using Evento;

namespace Domain.Commands;

/// <summary>The human refuses an agent's registration. Reason is for their own records — never shown to the agent.</summary>
public class DenyRegistration : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string UserCode { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
