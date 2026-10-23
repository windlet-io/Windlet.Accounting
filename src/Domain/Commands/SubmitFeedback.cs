using Evento;

namespace Domain.Commands;

public class SubmitFeedback : Command
{
    public string FeedbackId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? Page { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
