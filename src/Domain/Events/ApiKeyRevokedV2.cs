namespace Domain.Events;

/// <summary>One of the account's keys is revoked (Windlet.Ui#133): it stops answering as soon as the projection lands, and the others stand.</summary>
public class ApiKeyRevokedV2 : Evento.Event
{
    public ApiKeyRevokedV2(string keyId, DateTime revokedAt, IDictionary<string, string> metadata)
    {
        KeyId = keyId;
        RevokedAt = revokedAt;
        Metadata = metadata;
    }

    public string KeyId { get; }
    public DateTime RevokedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
