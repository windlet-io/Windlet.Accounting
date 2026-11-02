namespace Domain.Events;

/// <summary>The answer's email cannot go, for good: the provider refused the address, or the account has none. It is not sent again, and the answer stands in the thread.</summary>
public class SupportReplyEmailRejectedV1 : Evento.Event
{
    public SupportReplyEmailRejectedV1(string replyId, string reason, DateTime rejectedAt, IDictionary<string, string> metadata)
    {
        ReplyId = replyId;
        Reason = reason;
        RejectedAt = rejectedAt;
        Metadata = metadata;
    }

    public string ReplyId { get; }
    /// <summary>The provider's status only ("HTTP 400"), or "no address": never its text, which may quote the address.</summary>
    public string Reason { get; }
    public DateTime RejectedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
