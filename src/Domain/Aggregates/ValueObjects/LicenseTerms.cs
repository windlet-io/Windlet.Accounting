namespace Domain.Aggregates.ValueObjects;

public class LicenseTerms
{
    public string Id { get; }
    public string Name { get; }
    public string Description { get; }
    public decimal Price { get; }
    public string Currency { get; }
    public string BillingInterval { get; }
    public IReadOnlyList<string> Features { get; }
    public bool Popular { get; }
    public bool Enabled { get; }
    public decimal Order { get; }
    public bool Visible { get; }
    public Func<DateTime, DateTime>? Expiration { get; }

    public LicenseTerms(string id, string name, string description, decimal price, string currency, string billingInterval,
        IEnumerable<string> features, bool popular, bool enabled, decimal order, bool visible, Func<DateTime, DateTime>? expiration = null)
    {
        Id = id;
        Name = name;
        Description = description;
        Price = price;
        Currency = currency;
        BillingInterval = billingInterval;
        Features = features.ToList().AsReadOnly();
        Popular = popular;
        Enabled = enabled;
        Order = order;
        Visible = visible;
        Expiration = expiration;
    }

    public bool Matches(LicenseTerms? other)
    {
        if (other == null) return false;
        return Id == other.Id && 
               Name == other.Name && 
               Description == other.Description &&
               Price == other.Price &&
               Currency == other.Currency &&
               BillingInterval == other.BillingInterval &&
               Features.SequenceEqual(other.Features) &&
               Popular == other.Popular &&
               Enabled == other.Enabled &&
               Order == other.Order &&
               Visible == other.Visible;
    }
}