namespace Domain.Events;

/// <summary>The administrator refused. The request can never be exchanged for a key. Reason is their words — recorded, never shown to the agent.</summary>
public class AdminRegistrationDeniedV1 : Evento.Event
{
    public AdminRegistrationDeniedV1(string adminId, string? reason, DateTime deniedAt, IDictionary<string, string> metadata)
    {
        AdminId = adminId;
        Reason = reason;
        DeniedAt = deniedAt;
        Metadata = metadata;
    }

    public string AdminId { get; }
    public string? Reason { get; }
    public DateTime DeniedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
