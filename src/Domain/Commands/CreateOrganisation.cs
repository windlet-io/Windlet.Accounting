using Evento;

namespace Domain.Commands;

/// <summary>
/// A person opens an organisation: a tenant of its own, with a name, the legal entity its invoices name, and the person as
/// its owner. CorrelationId is the organisation's id, minted by the platform at the edge (lower case, never a Hanko id and
/// never chosen by the caller); TenantId is the creator's own account, bound by the edge to their session.
/// </summary>
public class CreateOrganisation : Command
{
    public string CorrelationId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string LegalName { get; set; } = string.Empty;
    public string? RegistrationNumber { get; set; }
    public List<string> AddressLines { get; set; } = [];
    public string Country { get; set; } = string.Empty;
    public string BillingEmail { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
