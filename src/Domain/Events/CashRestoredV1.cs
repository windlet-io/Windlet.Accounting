namespace Domain.Events;

/// <summary>
/// Cash taken back that came back to an account (behavioralstate/spec#203), a dispute won or a refund that failed: the Ref it was taken back under, the
/// cash it restores in whole millionths before tax, why and when.
/// </summary>
public class CashRestoredV1 : Evento.Event
{
    public CashRestoredV1(string @ref, long amount, string reason, DateTime at, IDictionary<string, string> metadata)
    {
        Ref = @ref;
        Amount = amount;
        Reason = reason;
        At = at;
        Metadata = metadata;
    }

    public string Ref { get; }
    public long Amount { get; }
    public string Reason { get; }
    public DateTime At { get; }
    public IDictionary<string, string> Metadata { get; }
}
