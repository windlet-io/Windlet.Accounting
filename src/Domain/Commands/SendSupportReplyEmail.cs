using Evento;

namespace Domain.Commands;

/// <summary>The support email process manager asks for an answer's email: only the platform's credential sends it, on the person's route.</summary>
public class SendSupportReplyEmail : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string ReplyId { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
