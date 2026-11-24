namespace Domain.Events;

/// <summary>The idle node's email cannot go to one of the account's people, for good: the provider refused the address. It is not sent again for that stretch.</summary>
public class IdleNodeEmailRejectedV1 : Evento.Event
{
    public IdleNodeEmailRejectedV1(string node, DateTime since, string memberId, string reason, DateTime rejectedAt, IDictionary<string, string> metadata)
    {
        Node = node;
        Since = since;
        MemberId = memberId;
        Reason = reason;
        RejectedAt = rejectedAt;
        Metadata = metadata;
    }

    public string Node { get; }
    public DateTime Since { get; }
    public string MemberId { get; }
    /// <summary>The provider's status only ("HTTP 400"): never its text, which may quote the address.</summary>
    public string Reason { get; }
    public DateTime RejectedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
