namespace Domain.Events;

/// <summary>An agent's self-onboarding started: pending, with the code the human will type. Never carries a key.</summary>
public class RegistrationRequestedV1 : Evento.Event
{
    public RegistrationRequestedV1(string agentLabel, string? email, string userCode, DateTime createdAt, DateTime expiresAt, IDictionary<string, string> metadata)
    {
        AgentLabel = agentLabel;
        Email = email;
        UserCode = userCode;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        Metadata = metadata;
    }

    public string AgentLabel { get; }
    public string? Email { get; }
    /// <summary>Normalised: 8 symbols, upper case, no separator.</summary>
    public string UserCode { get; }
    public DateTime CreatedAt { get; }
    public DateTime ExpiresAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
