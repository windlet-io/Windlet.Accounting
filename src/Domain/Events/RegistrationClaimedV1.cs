namespace Domain.Events;

/// <summary>The approved registration was exchanged for a key. The hash lives on the ACCOUNT stream (ApiKeyGeneratedV2), never here.</summary>
public class RegistrationClaimedV1 : Evento.Event
{
    public RegistrationClaimedV1(string tenantId, string keyLabel, DateTime claimedAt, IDictionary<string, string> metadata)
    {
        TenantId = tenantId;
        KeyLabel = keyLabel;
        ClaimedAt = claimedAt;
        Metadata = metadata;
    }

    public string TenantId { get; }
    public string KeyLabel { get; }
    public DateTime ClaimedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
