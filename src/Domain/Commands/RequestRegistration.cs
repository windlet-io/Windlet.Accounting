using Evento;

namespace Domain.Commands;

/// <summary>An agent asks to be onboarded. CorrelationId is the registration id AND the device code — a secret the agent minted.</summary>
public class RequestRegistration : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string AgentLabel { get; set; } = string.Empty;
    public string? Email { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
