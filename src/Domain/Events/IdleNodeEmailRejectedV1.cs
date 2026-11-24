namespace Domain.Events;

/// <summary>The idle node's email cannot go to one of the account's people, for good: the provider refused the address. It is not sent again for that stretch.</summary>
public class IdleNodeEmailRejectedV1 : Evento.Event
{
    public IdleNodeEmailRejectedV1(string node, DateTime since, string memberId, int stillOwed, string reason, DateTime rejectedAt, IDictionary<string, string> metadata)
    {
        Node = node;
        Since = since;
        MemberId = memberId;
        StillOwed = stillOwed;
        Reason = reason;
        RejectedAt = rejectedAt;
        Metadata = metadata;
    }

    public string Node { get; }
    public DateTime Since { get; }
    public string MemberId { get; }
    /// <summary>How many more of the account's people are owed this stretch's email with nothing recorded yet: at 0 the stretch is settled, and nobody asks again.</summary>
    public int StillOwed { get; }
    /// <summary>The provider's status only ("HTTP 400"): never its text, which may quote the address.</summary>
    public string Reason { get; }
    public DateTime RejectedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
