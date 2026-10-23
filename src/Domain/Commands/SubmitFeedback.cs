using Evento;

namespace Domain.Commands;

public class SubmitFeedback : Command
{
    public string FeedbackId { get; set; }
    public string TenantId { get; set; }
    public string Message { get; set; }
    public string Page { get; set; }
    public IDictionary<string, string> Metadata { get; set; }
}
