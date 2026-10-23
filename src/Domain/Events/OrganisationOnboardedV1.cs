namespace Domain.Events;

/// <summary>
/// An organisation's ACCOUNT is opened (behavioralstate/spec#123, decision 1), keyed by the id the platform minted: a tenant of
/// its own, with its name, the person who created it as its owner, and the legal entity its invoices name. Its people come
/// beside it on the same stream id (Collaborating, a later slice). Modelled on Sudio's WorkspaceOnboardedV1 without the
/// licence: Windlet bills by usage. The constructor's parameters mirror the properties, name for name: the store rebuilds an
/// event through its constructor.
/// </summary>
public class OrganisationOnboardedV1 : Evento.Event
{
    public OrganisationOnboardedV1(string name, string ownerId, DateTime createdAt, string legalName, string? registrationNumber,
        IReadOnlyList<string> addressLines, string country, string billingEmail, IDictionary<string, string> metadata)
    {
        Name = name;
        OwnerId = ownerId;
        CreatedAt = createdAt;
        LegalName = legalName;
        RegistrationNumber = registrationNumber;
        AddressLines = addressLines;
        Country = country;
        BillingEmail = billingEmail;
        Metadata = metadata;
    }

    public string Name { get; }
    /// <summary>The creator's own account id (their Hanko user id): the organisation's first owner.</summary>
    public string OwnerId { get; }
    public DateTime CreatedAt { get; }
    public string LegalName { get; }
    public string? RegistrationNumber { get; }
    public IReadOnlyList<string> AddressLines { get; }
    public string Country { get; }
    public string BillingEmail { get; }
    public IDictionary<string, string> Metadata { get; }
}
