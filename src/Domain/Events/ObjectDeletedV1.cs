namespace Domain.Events;

public class ObjectDeletedV1 : Evento.Event
{
    public ObjectDeletedV1(string key, long bytes, DateTime deletedAt, IDictionary<string, string> metadata)
    {
        Key = key;
        Bytes = bytes;
        DeletedAt = deletedAt;
        Metadata = metadata;
    }

    public string Key { get; }
    public long Bytes { get; }
    public DateTime DeletedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
