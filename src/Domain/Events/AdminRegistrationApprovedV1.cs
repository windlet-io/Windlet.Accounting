namespace Domain.Events;

/// <summary>An administrator approved the agent: the key, once claimed, is THAT administrator's.</summary>
public class AdminRegistrationApprovedV1 : Evento.Event
{
    public AdminRegistrationApprovedV1(string adminId, string? adminEmail, DateTime approvedAt, IDictionary<string, string> metadata)
    {
        AdminId = adminId;
        AdminEmail = adminEmail;
        ApprovedAt = approvedAt;
        Metadata = metadata;
    }

    public string AdminId { get; }
    public string? AdminEmail { get; }
    public DateTime ApprovedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
