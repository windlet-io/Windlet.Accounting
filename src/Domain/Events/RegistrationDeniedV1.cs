namespace Domain.Events;

/// <summary>The human refused. The device code can never be exchanged. Reason is the human's words — recorded, never shown to the agent.</summary>
public class RegistrationDeniedV1 : Evento.Event
{
    public RegistrationDeniedV1(string tenantId, string? reason, DateTime deniedAt, IDictionary<string, string> metadata)
    {
        TenantId = tenantId;
        Reason = reason;
        DeniedAt = deniedAt;
        Metadata = metadata;
    }

    public string TenantId { get; }
    public string? Reason { get; }
    public DateTime DeniedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
