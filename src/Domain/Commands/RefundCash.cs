using Evento;

namespace Domain.Commands;

/// <summary>
/// An administrator asks the provider to give back what a payment bought (behavioralstate/spec#203). RefundId is the provider's idempotent key; Amount
/// is the cash in whole millionths before tax, or null for all that is left of the payment. It appends nothing: the provider's webhook records the
/// cash taken back.
/// </summary>
public class RefundCash : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string RefundId { get; set; } = string.Empty;
    public string PaymentRef { get; set; } = string.Empty;
    public long? Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
