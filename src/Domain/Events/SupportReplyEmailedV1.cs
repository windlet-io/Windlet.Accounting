namespace Domain.Events;

/// <summary>The mail provider accepted the answer's email for delivery.</summary>
public class SupportReplyEmailedV1 : Evento.Event
{
    public SupportReplyEmailedV1(string replyId, DateTime emailedAt, IDictionary<string, string> metadata)
    {
        ReplyId = replyId;
        EmailedAt = emailedAt;
        Metadata = metadata;
    }

    public string ReplyId { get; }
    public DateTime EmailedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
