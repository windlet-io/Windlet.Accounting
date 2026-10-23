using Evento;

namespace Domain.Commands;

public class PostSupportReply : Command
{
    public string ReplyId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? AuthorEmail { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
