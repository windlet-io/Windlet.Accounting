namespace Domain.Events;

/// <summary>
/// An account bought cash and the provider confirmed the payment (behavioralstate/spec#203): what the payment is known by, the amount before tax in
/// whole millionths of its currency, what kind of purchase it was, the provider's references for the customer and the invoice, who started it and
/// when it was paid. The fact's sender is the system that relayed it; who bought it is BoughtBy. No card, tax id or tax amount is ever on it.
/// </summary>
public class CashBoughtV1 : Evento.Event
{
    public CashBoughtV1(string paymentRef, long amount, string currency, string kind, string customerRef, string? invoiceRef, string boughtBy, DateTime at, IDictionary<string, string> metadata)
    {
        PaymentRef = paymentRef;
        Amount = amount;
        Currency = currency;
        Kind = kind;
        CustomerRef = customerRef;
        InvoiceRef = invoiceRef;
        BoughtBy = boughtBy;
        At = at;
        Metadata = metadata;
    }

    public string PaymentRef { get; }
    public long Amount { get; }
    public string Currency { get; }
    public string Kind { get; }
    public string CustomerRef { get; }
    public string? InvoiceRef { get; }
    public string BoughtBy { get; }
    public DateTime At { get; }
    public IDictionary<string, string> Metadata { get; }
}
