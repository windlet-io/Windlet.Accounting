namespace Domain.Events;

/// <summary>History, for replay: the account's one key revoked. Nothing raises it since <see cref="ApiKeyRevokedV2"/>; it takes the account's <c>default</c> key.</summary>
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
