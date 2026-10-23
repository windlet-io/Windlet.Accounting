using Evento;

namespace Domain.Commands;

/// <summary>
/// An administrator's own answer to a person, on the admin lane: their session on the admin site, or the admin key
/// their agent holds. The edge binds <see cref="AuthorId"/> and <see cref="AuthorEmail"/> to the credential; the
/// payload never names the author. It lands on THE PERSON's stream, beside their own messages, as
/// <see cref="PostSupportReply"/> does: one timeline, two voices, one reply guard.
/// </summary>
public class SubmitSupportReply : Command
{
    public string ReplyId { get; set; } = string.Empty;
    /// <summary>The individual being answered: the stream this lands on.</summary>
    public string TenantId { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    /// <summary>The administrator who answered (the admin identity provider's id), set by the edge from the credential.</summary>
    public string AuthorId { get; set; } = string.Empty;
    /// <summary>Their email, from the credential. For the record: the person is answered by the platform, not by a name.</summary>
    public string? AuthorEmail { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
