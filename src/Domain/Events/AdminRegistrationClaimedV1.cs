namespace Domain.Events;

/// <summary>The approved request was exchanged for a key, once. The key itself is on the administrator's stream (AdminKeyIssuedV1), as a hash, never here.</summary>
public class AdminRegistrationClaimedV1 : Evento.Event
{
    public AdminRegistrationClaimedV1(string adminId, string keyLabel, DateTime claimedAt, IDictionary<string, string> metadata)
    {
        AdminId = adminId;
        KeyLabel = keyLabel;
        ClaimedAt = claimedAt;
        Metadata = metadata;
    }

    public string AdminId { get; }
    public string KeyLabel { get; }
    public DateTime ClaimedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
