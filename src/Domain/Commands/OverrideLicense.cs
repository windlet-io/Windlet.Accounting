using Evento;

namespace Domain.Commands;

public class OverrideLicense : Command
{
    public string UserId { get; set; }
    public string LicenseId { get; set; }
    public DateTime ExpiryDate { get; set; }
    public string BillingInterval { get; set; }
    public decimal Price { get; set; }
    public string Currency { get; set; }
    public IDictionary<string, string> Metadata { get; set; }
}
