namespace Domain.Events;

/// <summary>An agent's self-onboarding started: pending, with the code the human will type. Never carries a key.</summary>
public class RegistrationRequestedV1 : Evento.Event
{
    /// <summary>
    /// <paramref name="connection"/> and <paramref name="credentialLifetime"/> are OPTIONAL constructor parameters (BEST 0.9.17),
    /// so an event written before them deserialises unchanged: the repository's deserialiser matches parameters by name and fills
    /// a missing one with its default.
    /// </summary>
    public RegistrationRequestedV1(string agentLabel, string? email, string userCode, DateTime createdAt, DateTime expiresAt, IDictionary<string, string> metadata,
        string? connection = null, string? credentialLifetime = null)
    {
        AgentLabel = agentLabel;
        Email = email;
        UserCode = userCode;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        Metadata = metadata;
        Connection = connection;
        CredentialLifetime = credentialLifetime ?? "durable";
    }

    public string AgentLabel { get; }
    public string? Email { get; }
    /// <summary>Normalised: 8 symbols, upper case, no separator.</summary>
    public string UserCode { get; }
    public DateTime CreatedAt { get; }
    public DateTime ExpiresAt { get; }
    /// <summary>The connection's name the agent sent, given back as the token answer's name; null when it sent none.</summary>
    public string? Connection { get; }
    /// <summary>durable or session.</summary>
    public string CredentialLifetime { get; }
    public IDictionary<string, string> Metadata { get; }
}
