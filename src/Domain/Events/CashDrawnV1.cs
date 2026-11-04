namespace Domain.Events;

/// <summary>
/// Cash an order drew from an account (behavioralstate/spec#203): the order it is for, what kind of use it paid, the metered amount in whole millionths
/// of its currency and when the order ended. It can leave the balance below zero.
/// </summary>
public class CashDrawnV1 : Evento.Event
{
    public CashDrawnV1(string @ref, string kind, long amount, string currency, DateTime at, IDictionary<string, string> metadata)
    {
        Ref = @ref;
        Kind = kind;
        Amount = amount;
        Currency = currency;
        At = at;
        Metadata = metadata;
    }

    public string Ref { get; }
    public string Kind { get; }
    public long Amount { get; }
    public string Currency { get; }
    public DateTime At { get; }
    public IDictionary<string, string> Metadata { get; }
}
