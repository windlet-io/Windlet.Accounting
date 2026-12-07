namespace Domain.Events;

/// <summary>The mail provider accepted, for one of the account's people, the email that says a node sits idle since then (Windlet.Ui#204).</summary>
public class IdleNodeEmailedV1 : Evento.Event
{
    public IdleNodeEmailedV1(string node, DateTime since, string memberId, int stillOwed, DateTime emailedAt, IDictionary<string, string> metadata)
    {
        Node = node;
        Since = since;
        MemberId = memberId;
        StillOwed = stillOwed;
        EmailedAt = emailedAt;
        Metadata = metadata;
    }

    public string Node { get; }
    /// <summary>The idle stretch told, by when it began: with the node and the person, what makes a second email of it a redelivery.</summary>
    public DateTime Since { get; }
    /// <summary>Who was emailed: the person's account id, never their address.</summary>
    public string MemberId { get; }
    /// <summary>How many more of the account's people are owed this stretch's email with nothing recorded yet: at 0 the stretch is settled, and nobody asks again.</summary>
    public int StillOwed { get; }
    public DateTime EmailedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
