namespace Domain.Events;

public class LicenseRenewedV1 : Evento.Event
{
    public LicenseRenewedV1(string license, DateTime licenseExpiration, decimal price, string currency,
        string billingInterval, DateTime billingStart, IDictionary<string, string> metadata)
    {
        License = license;
        LicenseExpiration = licenseExpiration;
        Price = price;
        Currency = currency;
        BillingInterval = billingInterval;
        BillingStart = billingStart;
        Metadata = metadata;
    }

    public string License { get; }
    public DateTime LicenseExpiration { get; }
    public decimal Price { get; }
    public string Currency { get; }
    public string BillingInterval { get; }
    public DateTime BillingStart { get; }
    public IDictionary<string, string> Metadata { get; }
}
