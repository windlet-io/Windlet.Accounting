using Evento;

namespace Domain.Commands;

/// <summary>An administrator's agent asks for an admin key. CorrelationId is the registration id; the admin site's device endpoint sends it.</summary>
public class RequestAdminRegistration : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string AgentLabel { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
