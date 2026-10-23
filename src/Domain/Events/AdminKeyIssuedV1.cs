namespace Domain.Events;

/// <summary>An administrator holds a key: its hash, never the key. One key per administrator: a new one replaces the last.</summary>
public class AdminKeyIssuedV1 : Evento.Event
{
    public AdminKeyIssuedV1(string hash, string label, string? email, DateTime issuedAt, IDictionary<string, string> metadata)
    {
        Hash = hash;
        Label = label;
        Email = email;
        IssuedAt = issuedAt;
        Metadata = metadata;
    }

    public string Hash { get; }
    public string Label { get; }
    public string? Email { get; }
    public DateTime IssuedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
