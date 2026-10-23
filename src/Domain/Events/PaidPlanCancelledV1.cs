namespace Domain.Events;

public class PaidPlanCancelledV1 : Evento.Event
{
    public PaidPlanCancelledV1(string license, string reason, IDictionary<string, string> metadata)
    {
        License = license;
        Reason = reason;
        Metadata = metadata;
    }

    public string License { get; }
    public string Reason { get; }
    public IDictionary<string, string> Metadata { get; }
}
