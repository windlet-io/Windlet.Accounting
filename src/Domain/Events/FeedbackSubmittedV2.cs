namespace Domain.Events;

/// <summary>
/// A person wrote to us, with what their client could see of that moment. <see cref="FeedbackSubmittedV1"/> with the context and
/// the trail, and without the address: the mailer reads it from the account, and no projection needs it. Time is `$applies` in
/// the metadata; who sent it, the person or their agent, is its sender-id and sender-kind.
/// </summary>
public class FeedbackSubmittedV2 : Evento.Event
{
    public FeedbackSubmittedV2(string feedbackId, string message, string page, IDictionary<string, string> context, IReadOnlyList<string> trail, IDictionary<string, string> metadata)
    {
        FeedbackId = feedbackId;
        Message = message;
        Page = page;
        Context = context;
        Trail = trail;
        Metadata = metadata;
    }

    public string FeedbackId { get; }
    public string Message { get; }
    /// <summary>The path they were on, nothing after it; empty when they gave none.</summary>
    public string Page { get; }
    public IDictionary<string, string> Context { get; }
    public IReadOnlyList<string> Trail { get; }
    public IDictionary<string, string> Metadata { get; }
}
