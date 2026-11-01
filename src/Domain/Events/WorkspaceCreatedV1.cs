namespace Domain.Events;

/// <summary>The workspace's people begin: its owner is the person who created it.</summary>
public class WorkspaceCreatedV1 : Evento.Event
{
    public WorkspaceCreatedV1(string name, string ownerId, string? ownerEmail, DateTime createdAt, IDictionary<string, string> metadata)
    {
        Name = name;
        OwnerId = ownerId;
        OwnerEmail = ownerEmail;
        CreatedAt = createdAt;
        Metadata = metadata;
    }

    public string Name { get; }
    public string OwnerId { get; }
    public string? OwnerEmail { get; }
    public DateTime CreatedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
