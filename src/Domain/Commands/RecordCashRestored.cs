using Evento;

namespace Domain.Commands;

/// <summary>Cash taken back that came back (behavioralstate/spec#203), relayed from the provider's verified webhook, under the Ref it was taken back by. The same Ref again counts once.</summary>
public class RecordCashRestored : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Ref { get; set; } = string.Empty;
    public long Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTime At { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
