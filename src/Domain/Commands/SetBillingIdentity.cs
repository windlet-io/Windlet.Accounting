using Evento;

namespace Domain.Commands;

/// <summary>
/// Sets the legal entity the account's invoices name, whole: every field as it should stand from here. Sent by the person
/// or their agent on their own account (a sole trader), or by a workspace's owner on its route (Windlet.Ui#96 decision 9). TenantId is the account, bound by the edge to the route.
/// </summary>
public class SetBillingIdentity : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string LegalName { get; set; } = string.Empty;
    public string? RegistrationNumber { get; set; }
    public List<string> AddressLines { get; set; } = [];
    public string Country { get; set; } = string.Empty;
    public string BillingEmail { get; set; } = string.Empty;
    public string? PostalCode { get; set; }
    public string? State { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
