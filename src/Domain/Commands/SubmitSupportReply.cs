using Evento;

namespace Domain.Commands;

/// <summary>
/// An administrator's own answer to a person, on the admin lane: their session on the admin site, or the admin key their agent
/// holds. Who answered is the command's sender, never a field. It lands on THE PERSON's stream, beside their own messages.
/// </summary>
public class SubmitSupportReply : Command
{
    public string ReplyId { get; set; } = string.Empty;
    /// <summary>The person being answered: the stream this lands on.</summary>
    public string TenantId { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
