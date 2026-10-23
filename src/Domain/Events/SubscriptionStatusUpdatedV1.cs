namespace Domain.Events;

public class SubscriptionStatusUpdatedV1 : Evento.Event
{
    public SubscriptionStatusUpdatedV1(bool subscriptionCancelAtPeriodEnd, IDictionary<string, string> metadata)
    {
        SubscriptionCancelAtPeriodEnd = subscriptionCancelAtPeriodEnd;
        Metadata = metadata;
    }

    public bool SubscriptionCancelAtPeriodEnd { get; }
    public IDictionary<string, string> Metadata { get; }
}
