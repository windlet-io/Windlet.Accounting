namespace Domain.Events;

/// <summary>The owner closed the workspace for good; nobody works in it any more. Its account closes in the same act.</summary>
public class WorkspaceClosedV1 : Evento.Event
{
    public WorkspaceClosedV1(string closedBy, DateTime closedAt, IDictionary<string, string> metadata)
    {
        ClosedBy = closedBy;
        ClosedAt = closedAt;
        Metadata = metadata;
    }

    public string ClosedBy { get; }
    public DateTime ClosedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
