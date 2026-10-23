namespace Domain.Events;

/// <summary>The administrator's key opens nothing any more.</summary>
public class AdminKeyRevokedV1 : Evento.Event
{
    public AdminKeyRevokedV1(DateTime revokedAt, IDictionary<string, string> metadata)
    {
        RevokedAt = revokedAt;
        Metadata = metadata;
    }

    public DateTime RevokedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
