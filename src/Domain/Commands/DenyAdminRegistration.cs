using Evento;

namespace Domain.Commands;

/// <summary>An administrator refuses their agent's registration. Reason is for the record — never shown to the agent.</summary>
public class DenyAdminRegistration : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string AdminId { get; set; } = string.Empty;
    public string UserCode { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
