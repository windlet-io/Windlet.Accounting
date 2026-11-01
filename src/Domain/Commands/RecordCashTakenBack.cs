using Evento;

namespace Domain.Commands;

/// <summary>A refund or a dispute's withdrawal the provider told (behavioralstate/spec#203), relayed from its verified webhook. The same Ref again counts once.</summary>
public class RecordCashTakenBack : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Ref { get; set; } = string.Empty;
    public string PaymentRef { get; set; } = string.Empty;
    public long Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTime At { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
