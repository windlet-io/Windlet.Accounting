using Evento;

namespace Domain.Commands;

public class RenewLicense : Command
{
    public string UserId { get; set; }
    public string License { get; set; }
    public string BillingInterval { get; set; }
    public decimal? PricePaid { get; set; }
    public IDictionary<string, string> Metadata { get; set; }
}