namespace Domain.Events;

/// <summary>A person's name for a model (Windlet.Ui#276), for the upload or order its Anchor names; Name null gives it back the name made for it.</summary>
public class ModelNameSetV1 : Evento.Event
{
    public ModelNameSetV1(string model, string anchor, string? anchorKey, string? name, DateTime setAt, IDictionary<string, string> metadata)
    {
        Model = model;
        Anchor = anchor;
        AnchorKey = anchorKey;
        Name = name;
        SetAt = setAt;
        Metadata = metadata;
    }

    public string Model { get; }
    public string Anchor { get; }
    public string? AnchorKey { get; }
    public string? Name { get; }
    public DateTime SetAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
