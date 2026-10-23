namespace Domain.Events.ManagingPlatform;

public class LicenseConfiguredV1 : Evento.Event
{
    public string LicenseId { get; }
    public string Name { get; }
    public string Description { get; }
    public decimal Price { get; }
    public string Currency { get; }
    public string BilledInterval { get; }
    public IReadOnlyList<string> Features { get; }
    public bool Popular { get; }
    public bool Enabled { get; }
    public decimal Order { get; }
    public bool Visible { get; }
    public IDictionary<string, string> Metadata { get; }

    public LicenseConfiguredV1(
        string licenseId,
        string name,
        string description,
        decimal price,
        string currency,
        string billedInterval,
        IReadOnlyList<string> features,
        bool popular,
        bool enabled,
        decimal order,
        bool visible,
        IDictionary<string, string> metadata)
    {
        LicenseId = licenseId;
        Name = name;
        Description = description;
        Price = price;
        Currency = currency;
        BilledInterval = billedInterval;
        Features = features;
        Popular = popular;
        Enabled = enabled;
        Order = order;
        Visible = visible;
        Metadata = metadata;
    }
}