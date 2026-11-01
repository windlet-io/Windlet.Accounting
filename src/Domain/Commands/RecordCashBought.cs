using Evento;

namespace Domain.Commands;

/// <summary>
/// A payment the provider confirmed (behavioralstate/spec#203), relayed by the edge from its verified webhook: a client never reports its own payment.
/// The same PaymentRef again counts once.
/// </summary>
public class RecordCashBought : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string PaymentRef { get; set; } = string.Empty;
    public long Amount { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string CustomerRef { get; set; } = string.Empty;
    public string? InvoiceRef { get; set; }
    public string BoughtBy { get; set; } = string.Empty;
    public DateTime At { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
