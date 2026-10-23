using Evento;

namespace Domain.Commands;

public class CancelPaidPlan : Command
{
    public string CorrelationId { get; set; }
    public string UserId { get; set; }
    public string StripeCustomerId { get; set; }
    public string Reason { get; set; }
    public IDictionary<string, string> Metadata { get; set; }
}
