namespace Domain.Events;

public class PaymentStatusUpdatedV1 : Evento.Event
{
    public PaymentStatusUpdatedV1(bool paymentFailed, IDictionary<string, string> metadata)
    {
        PaymentFailed = paymentFailed;
        Metadata = metadata;
    }

    public bool PaymentFailed { get; }
    public IDictionary<string, string> Metadata { get; }
}
