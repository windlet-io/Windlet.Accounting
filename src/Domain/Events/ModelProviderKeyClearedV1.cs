namespace Domain.Events;

/// <summary>The account's key for one model provider is dropped.</summary>
public class ModelProviderKeyClearedV1 : Evento.Event
{
    public ModelProviderKeyClearedV1(string provider, DateTime clearedAt, IDictionary<string, string> metadata)
    {
        Provider = provider;
        ClearedAt = clearedAt;
        Metadata = metadata;
    }

    public string Provider { get; }
    public DateTime ClearedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
