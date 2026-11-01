namespace Domain.Events;

/// <summary>
/// Cash the provider says left an account (behavioralstate/spec#203), a refund or a dispute's withdrawal: what the reversal is known by, the payment
/// it reverses, the cash it takes in whole millionths before tax, why and when. It can leave the balance negative.
/// </summary>
public class CashTakenBackV1 : Evento.Event
{
    public CashTakenBackV1(string @ref, string paymentRef, long amount, string reason, DateTime at, IDictionary<string, string> metadata)
    {
        Ref = @ref;
        PaymentRef = paymentRef;
        Amount = amount;
        Reason = reason;
        At = at;
        Metadata = metadata;
    }

    public string Ref { get; }
    public string PaymentRef { get; }
    public long Amount { get; }
    public string Reason { get; }
    public DateTime At { get; }
    public IDictionary<string, string> Metadata { get; }
}
