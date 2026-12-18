namespace Domain.Events;

/// <summary>The workspace is entered through this directory from then on (Windlet.Ui#41): Provider is microsoft or google, Directory the provider's own id of it, the Entra tenant id or the Google Workspace domain.</summary>
public class DirectoryConnectedV1 : Evento.Event
{
    public DirectoryConnectedV1(string provider, string directory, string connectedBy, DateTime connectedAt, IDictionary<string, string> metadata)
    {
        Provider = provider;
        Directory = directory;
        ConnectedBy = connectedBy;
        ConnectedAt = connectedAt;
        Metadata = metadata;
    }

    public string Provider { get; }
    public string Directory { get; }
    public string ConnectedBy { get; }
    public DateTime ConnectedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
