using Evento;

namespace Domain.Commands;

/// <summary>A person writes to the people who run Windlet, on their own account's thread, with what their client can see of that moment.</summary>
public class SubmitFeedback : Command
{
    public string FeedbackId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? Page { get; set; }
    public Dictionary<string, string>? Context { get; set; }
    public List<string>? Trail { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
