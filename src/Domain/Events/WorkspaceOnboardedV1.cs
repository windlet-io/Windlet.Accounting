namespace Domain.Events;

/// <summary>A workspace's ACCOUNT is opened (behavioralstate/spec#200), keyed by the id the platform minted: a tenant of its own, with its
/// name and the person who created it as its owner. Its people are beside it on the same stream id (Collaborating, as Sudio's).
/// Modelled on Sudio's WorkspaceOnboardedV1 without the licence: Windlet bills by usage. The constructor's parameters mirror the
/// properties, name for name: the store rebuilds an event through its constructor.</summary>
public class WorkspaceOnboardedV1 : Evento.Event
{
    public WorkspaceOnboardedV1(string name, string ownerId, DateTime createdAt, IDictionary<string, string> metadata)
    {
        Name = name;
        OwnerId = ownerId;
        CreatedAt = createdAt;
        Metadata = metadata;
    }

    public string Name { get; }
    /// <summary>The creator's own account id (their Hanko user id): the workspace's first owner.</summary>
    public string OwnerId { get; }
    public DateTime CreatedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
