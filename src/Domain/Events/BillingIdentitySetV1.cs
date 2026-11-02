namespace Domain.Events;

/// <summary>
/// The legal entity the account's invoices name, set or changed (behavioralstate/spec#123, decision 1): on a workspace's
/// account, or on a person's, a sole trader's. The whole identity, as it stands from here: an
/// invoice reads the latest one. The constructor's parameters mirror the properties, name for name.
/// </summary>
public class BillingIdentitySetV1 : Evento.Event
{
    public BillingIdentitySetV1(string legalName, string? registrationNumber, IReadOnlyList<string> addressLines, string country,
        string billingEmail, DateTime setAt, IDictionary<string, string> metadata, string? postalCode = null, string? state = null)
    {
        LegalName = legalName;
        RegistrationNumber = registrationNumber;
        AddressLines = addressLines;
        Country = country;
        BillingEmail = billingEmail;
        SetAt = setAt;
        Metadata = metadata;
        PostalCode = postalCode;
        State = state;
    }

    public string LegalName { get; }
    public string? RegistrationNumber { get; }
    public IReadOnlyList<string> AddressLines { get; }
    public string Country { get; }
    public string BillingEmail { get; }
    public string? PostalCode { get; }
    public string? State { get; }
    public DateTime SetAt { get; }
    public IDictionary<string, string> Metadata { get; }
}
