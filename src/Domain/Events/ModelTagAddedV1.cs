namespace Domain.Events;

/// <summary>One tag added to a model (Windlet.Ui#276), for the upload or order its Anchor names.</summary>
public class ModelTagAddedV1 : Evento.Event
{
    public ModelTagAddedV1(string model, string anchor, string? anchorKey, string tag, DateTime addedAt, IDictionary<string, string> metadata)
    {
        Model = model;
        Anchor = anchor;
        AnchorKey = anchorKey;
        Tag = tag;
        AddedAt = addedAt;
        Metadata = metadata;
    }

    public string Model { get; }
    public string Anchor { get; }
    public string? AnchorKey { get; }
    public string Tag { get; }
    public DateTime AddedAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
