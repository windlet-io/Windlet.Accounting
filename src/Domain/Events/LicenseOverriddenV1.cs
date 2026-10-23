namespace Domain.Events;

public class LicenseOverriddenV1 : Evento.Event
{
    public LicenseOverriddenV1(
        string licenseId,
        string license,
        DateTime licenseExpiration,
        decimal price,
        string currency,
        string billingInterval,
        IDictionary<string, string> metadata)
    {
        LicenseId = licenseId;
        License = license;
        LicenseExpiration = licenseExpiration;
        Price = price;
        Currency = currency;
        BillingInterval = billingInterval;
        Metadata = metadata;
    }

    public string LicenseId { get; }
    public string License { get; }
    public DateTime LicenseExpiration { get; }
    public decimal Price { get; }
    public string Currency { get; }
    public string BillingInterval { get; }
    public IDictionary<string, string> Metadata { get; }
}
