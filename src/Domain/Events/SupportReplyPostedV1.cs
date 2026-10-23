namespace Domain.Events;

// Our side of the support conversation. The user's side is FeedbackSubmittedV1 — together they form
// one rolling thread per individual (the stream IS the thread, in order, no ticket ids).
// Email is the USER's email, carried for the same reason FeedbackSubmittedV1 carries it: projections
// must not have to join. AuthorEmail is whoever on our side wrote the reply.
public class SupportReplyPostedV1 : Evento.Event
{
    public SupportReplyPostedV1(string replyId, string message, string authorEmail, string email, IDictionary<string, string> metadata)
    {
        ReplyId = replyId;
        Message = message;
        AuthorEmail = authorEmail;
        Email = email;
        Metadata = metadata;
    }

    public string ReplyId { get; }
    public string Message { get; }
    public string AuthorEmail { get; }
    public string Email { get; }
    public IDictionary<string, string> Metadata { get; }
}
