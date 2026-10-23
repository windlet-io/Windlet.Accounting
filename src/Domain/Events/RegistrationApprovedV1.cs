namespace Domain.Events;

/// <summary>A signed-in human approved the registration for THEIR account: from here the device code can be exchanged for a key.</summary>
public class RegistrationApprovedV1 : Evento.Event
{
    public RegistrationApprovedV1(string tenantId, DateTime approvedAt, IDictionary<string, string> metadata)
    {
        TenantId = tenantId;
        ApprovedAt = approvedAt;
        Metadata = metadata;
    }

    public string TenantId { get; }
    public DateTime ApprovedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
