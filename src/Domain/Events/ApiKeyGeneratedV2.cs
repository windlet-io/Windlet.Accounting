namespace Domain.Events;

/// <summary>A key added to the account beside those it holds (Windlet.Ui#133): its id, its hash, and who it was issued to, empty when nobody named it.</summary>
public class ApiKeyGeneratedV2 : Evento.Event
{
    public ApiKeyGeneratedV2(string keyId, string hash, string keyLabel, IDictionary<string, string> metadata)
    {
        KeyId = keyId;
        Hash = hash;
        KeyLabel = keyLabel;
        Metadata = metadata;
    }

    public string KeyId { get; }
    public string Hash { get; }
    public string KeyLabel { get; }
    public IDictionary<string, string> Metadata { get; }
}
