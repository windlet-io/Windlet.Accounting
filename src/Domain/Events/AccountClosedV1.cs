namespace Domain.Events;

/// <summary>
/// The account is closed. The key went with it; what follows belongs to the projector: the profile leaves the admin
/// list and the key stops answering as soon as the projection lands.
/// </summary>
public class AccountClosedV1 : Evento.Event
{
    public AccountClosedV1(string? reason, DateTime closedAt, IDictionary<string, string> metadata)
    {
        Reason = reason;
        ClosedAt = closedAt;
        Metadata = metadata;
    }

    public string? Reason { get; }
    public DateTime ClosedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
