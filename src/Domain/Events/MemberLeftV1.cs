namespace Domain.Events;

/// <summary>A member left on their own word.</summary>
public class MemberLeftV1 : Evento.Event
{
    public MemberLeftV1(string memberId, DateTime leftAt, IDictionary<string, string> metadata)
    {
        MemberId = memberId;
        LeftAt = leftAt;
        Metadata = metadata;
    }

    public string MemberId { get; }
    public DateTime LeftAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
