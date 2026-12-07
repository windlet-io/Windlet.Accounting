namespace Domain.Events;

/// <summary>
/// An administrator gave an account cash (Windlet.Ui#96): the grant's id, its amount in whole millionths of the menu's
/// currency, why and when. Who granted it is the metadata's sender-id and sender-kind (Windlet.Ui#48).
/// </summary>
public class CashGrantedV1 : Evento.Event
{
    public CashGrantedV1(string grantId, long amount, string reason, DateTime at, IDictionary<string, string> metadata)
    {
        GrantId = grantId;
        Amount = amount;
        Reason = reason;
        At = at;
        Metadata = metadata;
    }

    public string GrantId { get; }
    public long Amount { get; }
    public string Reason { get; }
    public DateTime At { get; }
    public IDictionary<string, string> Metadata { get; }
}
