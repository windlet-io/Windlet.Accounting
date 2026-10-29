namespace Domain.Events;

public class ObjectStoredV1 : Evento.Event
{
    public ObjectStoredV1(string key, long bytes, long replacedBytes, string upload, DateTime storedAt, IDictionary<string, string> metadata)
    {
        Key = key;
        Bytes = bytes;
        ReplacedBytes = replacedBytes;
        Upload = upload;
        StoredAt = storedAt;
        Metadata = metadata;
    }

    public string Key { get; }
    public long Bytes { get; }
    public long ReplacedBytes { get; }
    public string Upload { get; }
    public DateTime StoredAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
