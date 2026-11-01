namespace Domain.Events;

/// <summary>The owner took a member out.</summary>
public class MemberRemovedV1 : Evento.Event
{
    public MemberRemovedV1(string memberId, string removedBy, DateTime removedAt, IDictionary<string, string> metadata)
    {
        MemberId = memberId;
        RemovedBy = removedBy;
        RemovedAt = removedAt;
        Metadata = metadata;
    }

    public string MemberId { get; }
    public string RemovedBy { get; }
    public DateTime RemovedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
