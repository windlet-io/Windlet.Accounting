namespace Domain.Events;

/// <summary>
/// One of the account's own settings holds a new value from here (Windlet.Ui#47 decision 9): its name, its
/// canonical text and when. Who set it is the metadata's sender-id and sender-kind (Windlet.Ui#48). A setting no event names holds
/// the edge's catalogue default.
/// </summary>
public class TenantSettingSetV1 : Evento.Event
{
    public TenantSettingSetV1(string name, string value, DateTime setAt, IDictionary<string, string> metadata)
    {
        Name = name;
        Value = value;
        SetAt = setAt;
        Metadata = metadata;
    }

    public string Name { get; }
    public string Value { get; }
    public DateTime SetAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
