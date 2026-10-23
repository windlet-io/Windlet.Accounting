using Evento;

namespace Domain.Commands;

public class UpdateSubscriptionStatus : Command
{
    public string CorrelationId { get; set; }
    public string UserId { get; set; }
    public bool SubscriptionCancelAtPeriodEnd { get; set; }
    public IDictionary<string, string> Metadata { get; set; }
}
