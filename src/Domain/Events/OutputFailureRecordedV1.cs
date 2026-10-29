namespace Domain.Events;

public class OutputFailureRecordedV1 : Evento.Event
{
    public OutputFailureRecordedV1(string order, string reason, DateTime recordedAt, IDictionary<string, string> metadata)
    {
        Order = order;
        Reason = reason;
        RecordedAt = recordedAt;
        Metadata = metadata;
    }

    public string Order { get; }
    public string Reason { get; }
    public DateTime RecordedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
