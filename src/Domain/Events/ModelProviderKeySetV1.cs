namespace Domain.Events;

/// <summary>The account's own key for one model provider, encrypted. A second set for the same provider supersedes (a new ciphertext, a new nonce).</summary>
public class ModelProviderKeySetV1 : Evento.Event
{
    public ModelProviderKeySetV1(string provider, string keyCiphertext, string keyHint, DateTime setAt, IDictionary<string, string> metadata)
    {
        Provider = provider;
        KeyCiphertext = keyCiphertext;
        KeyHint = keyHint;
        SetAt = setAt;
        Metadata = metadata;
    }

    public string Provider { get; }
    /// <summary>AES-256-GCM of the key under ENCRYPTION_KEY. Never a plaintext; never served by the Api.</summary>
    public string KeyCiphertext { get; }
    /// <summary>The key's last four characters: what the account page shows so the person knows which key is set.</summary>
    public string KeyHint { get; }
    public DateTime SetAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
