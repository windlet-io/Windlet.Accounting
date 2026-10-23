namespace Domain.Events;

public class FeedbackSubmittedV1 : Evento.Event
{
    public FeedbackSubmittedV1(string feedbackId, string message, string page, string email, IDictionary<string, string> metadata)
    {
        FeedbackId = feedbackId;
        Message = message;
        Page = page;
        Email = email;
        Metadata = metadata;
    }

    public string FeedbackId { get; }
    public string Message { get; }
    public string Page { get; }
    public string Email { get; }
    public IDictionary<string, string> Metadata { get; }
}
