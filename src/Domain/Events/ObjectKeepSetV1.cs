namespace Domain.Events;

/// <summary>How long one object is kept, its own value over the account's and the platform's (Windlet.Ui#248): Days counted from when it was stored (0 until it is deleted), or Until a moment; neither gives it back to theirs.</summary>
public class ObjectKeepSetV1 : Evento.Event
{
    public ObjectKeepSetV1(string key, int? days, DateTime? until, DateTime setAt, IDictionary<string, string> metadata)
    {
        Key = key;
        Days = days;
        Until = until;
        SetAt = setAt;
        Metadata = metadata;
    }

    public string Key { get; }
    public int? Days { get; }
    public DateTime? Until { get; }
    public DateTime SetAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
