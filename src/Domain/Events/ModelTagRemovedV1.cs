namespace Domain.Events;

/// <summary>One tag taken off a model (Windlet.Ui#276), for the upload or order its Anchor names.</summary>
public class ModelTagRemovedV1 : Evento.Event
{
    public ModelTagRemovedV1(string model, string anchor, string? anchorKey, string tag, DateTime removedAt, IDictionary<string, string> metadata)
    {
        Model = model;
        Anchor = anchor;
        AnchorKey = anchorKey;
        Tag = tag;
        RemovedAt = removedAt;
        Metadata = metadata;
    }

    public string Model { get; }
    public string Anchor { get; }
    public string? AnchorKey { get; }
    public string Tag { get; }
    public DateTime RemovedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
