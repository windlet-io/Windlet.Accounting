namespace Domain.Events;

/// <summary>
/// We answered. Who answered is the metadata's sender-id and sender-kind (Windlet.Ui#48), which V2 carried as fields. The answer stands
/// in the thread whatever comes of its email. Time is `$applies` in the metadata.
/// </summary>
public class SupportReplyPostedV3 : Evento.Event
{
    public SupportReplyPostedV3(string replyId, string message, IDictionary<string, string> metadata)
    {
        ReplyId = replyId;
        Message = message;
        Metadata = metadata;
    }

    public string ReplyId { get; }
    public string Message { get; }
    public IDictionary<string, string> Metadata { get; }
}
