namespace Domain.Events;

/// <summary>
/// We answered, and the record knows which administrator did: <see cref="SupportReplyPostedV1"/> with the author's id
/// beside their email. V1 stays as it is for the platform credential's reply; both share the one reply timeline on the
/// individual's stream. Time is `$applies` in the metadata, as on V1 — never a property.
/// </summary>
public class SupportReplyPostedV2 : Evento.Event
{
    public SupportReplyPostedV2(string replyId, string message, string authorId, string authorEmail, string email, IDictionary<string, string> metadata)
    {
        ReplyId = replyId;
        Message = message;
        AuthorId = authorId;
        AuthorEmail = authorEmail;
        Email = email;
        Metadata = metadata;
    }

    public string ReplyId { get; }
    public string Message { get; }
    /// <summary>The administrator who answered: the admin identity provider's id, bound by the edge to their session or their agent's key.</summary>
    public string AuthorId { get; }
    /// <summary>Their email, for the record: the person is answered by the platform, not by a name.</summary>
    public string AuthorEmail { get; }
    /// <summary>The individual's own email, as on V1 — carried so projections never join.</summary>
    public string Email { get; }
    public IDictionary<string, string> Metadata { get; }
}
