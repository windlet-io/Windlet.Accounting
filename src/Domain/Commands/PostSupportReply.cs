using Evento;

namespace Domain.Commands;

public class PostSupportReply : Command
{
    public string ReplyId { get; set; }
    public string TenantId { get; set; }
    public string Message { get; set; }
    public string AuthorEmail { get; set; }
    public IDictionary<string, string> Metadata { get; set; }
}
