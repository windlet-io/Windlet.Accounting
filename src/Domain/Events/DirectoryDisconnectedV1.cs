namespace Domain.Events;

/// <summary>The workspace is entered through no directory any more. DisconnectedBy is its owner, or the administrator who did it; which of the two is the metadata's sender-kind.</summary>
public class DirectoryDisconnectedV1 : Evento.Event
{
    public DirectoryDisconnectedV1(string provider, string directory, string disconnectedBy, DateTime disconnectedAt, IDictionary<string, string> metadata)
    {
        Provider = provider;
        Directory = directory;
        DisconnectedBy = disconnectedBy;
        DisconnectedAt = disconnectedAt;
        Metadata = metadata;
    }

    public string Provider { get; }
    public string Directory { get; }
    public string DisconnectedBy { get; }
    public DateTime DisconnectedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
