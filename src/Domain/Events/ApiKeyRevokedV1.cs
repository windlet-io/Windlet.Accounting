namespace Domain.Events;

/// <summary>The account's agent key is revoked: it stops answering as soon as the projection lands, and the account holds no key until the next one.</summary>
public class ApiKeyRevokedV1 : Evento.Event
{
    public ApiKeyRevokedV1(DateTime revokedAt, IDictionary<string, string> metadata)
    {
        RevokedAt = revokedAt;
        Metadata = metadata;
    }

    public DateTime RevokedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
