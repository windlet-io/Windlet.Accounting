using Evento;

namespace Domain.Commands;

public class ConfigureIndividual : Command
{
    public string UserId { get; set; }
    public string License { get; set; }
    public string BillingInterval { get; set; }
    public string StripeCustomerId { get; set; }
    public IDictionary<string, string> Metadata { get; set; }
}