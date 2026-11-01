namespace Domain.Events;

/// <summary>The owner handed the workspace to a member, who owns it from then on; the former owner stays a member.</summary>
public class WorkspaceHandedOverV1 : Evento.Event
{
    public WorkspaceHandedOverV1(string fromOwnerId, string toOwnerId, DateTime handedOverAt, IDictionary<string, string> metadata)
    {
        FromOwnerId = fromOwnerId;
        ToOwnerId = toOwnerId;
        HandedOverAt = handedOverAt;
        Metadata = metadata;
    }

    public string FromOwnerId { get; }
    public string ToOwnerId { get; }
    public DateTime HandedOverAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
