namespace Domain.Events;

/// <summary>An administrator's agent asked for an admin key: a pending request with the code the administrator will be shown. Never carries a key.</summary>
public class AdminRegistrationRequestedV1 : Evento.Event
{
    public AdminRegistrationRequestedV1(string agentLabel, string userCode, DateTime createdAt, DateTime expiresAt, IDictionary<string, string> metadata)
    {
        AgentLabel = agentLabel;
        UserCode = userCode;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        Metadata = metadata;
    }

    public string AgentLabel { get; }
    /// <summary>Normalised: 8 symbols, upper case, no separator.</summary>
    public string UserCode { get; }
    public DateTime CreatedAt { get; }
    public DateTime ExpiresAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
