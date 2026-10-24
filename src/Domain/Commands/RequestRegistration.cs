using Evento;

namespace Domain.Commands;

/// <summary>An agent asks to be onboarded. CorrelationId is the registration id AND the device code — a secret the agent minted.</summary>
public class RequestRegistration : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string AgentLabel { get; set; } = string.Empty;
    public string? Email { get; set; }
    /// <summary>The connection's name the agent sent (BEST 0.9.17), given back as the token answer's name; null when it sent none.</summary>
    public string? Connection { get; set; }
    /// <summary>durable (the default) or session: how long the key the agent claims is meant to live.</summary>
    public string? CredentialLifetime { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
