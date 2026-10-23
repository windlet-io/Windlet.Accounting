namespace Domain.Events;

public class IndividualOnboardedV1 : Evento.Event
{
    public IndividualOnboardedV1(string email, string license, DateTime licenseExpiration, decimal price, string currency,
        string billingInterval, IReadOnlyList<string> features, DateTime billingStart,
        IDictionary<string, string> metadata)
    {
        Email = email;
        License = license;
        LicenseExpiration = licenseExpiration;
        Price = price;
        Currency = currency;
        BillingInterval = billingInterval;
        Features = features;
        BillingStart = billingStart;
        Metadata = metadata;
    }

    public string Email { get; }
    public string License { get; }
    public DateTime LicenseExpiration { get; }
    public decimal Price { get; }
    public string Currency { get; }
    public string BillingInterval { get; }
    public IReadOnlyList<string> Features { get; }
    public DateTime BillingStart { get; }
    public IDictionary<string, string> Metadata { get; }
}