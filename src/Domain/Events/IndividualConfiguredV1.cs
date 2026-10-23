namespace Domain.Events;

public class IndividualConfiguredV1 : Evento.Event
{
    public IndividualConfiguredV1(string license, DateTime licenseExpiration, decimal price, string currency,
        string billingInterval, IReadOnlyList<string> features, DateTime billingStart,
        string stripeCustomerId, IDictionary<string, string> metadata)
    {
        License = license;
        LicenseExpiration = licenseExpiration;
        Price = price;
        Currency = currency;
        BillingInterval = billingInterval;
        Features = features;
        BillingStart = billingStart;
        StripeCustomerId = stripeCustomerId;
        Metadata = metadata;
    }

    public string License { get; }
    public DateTime LicenseExpiration { get; }
    public decimal Price { get; }
    public string Currency { get; }
    public string BillingInterval { get; }
    public IReadOnlyList<string> Features { get; }
    public DateTime BillingStart { get; }
    public string StripeCustomerId { get; }
    public IDictionary<string, string> Metadata { get; }
}