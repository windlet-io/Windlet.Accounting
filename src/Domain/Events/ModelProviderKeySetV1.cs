namespace Domain.Events;

/// <summary>
/// The account holds its own key for a model provider from here: the key encrypted, its last four characters for the account page
/// and when. A later key for the same provider supersedes it. Who set it is the metadata's sender-id and sender-kind.
/// </summary>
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
    public string KeyCiphertext { get; }
    public string KeyHint { get; }
    public DateTime SetAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
