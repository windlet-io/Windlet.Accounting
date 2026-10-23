using Evento;

namespace Domain.Commands;

public class UpdatePaymentStatus : Command
{
    public string CorrelationId { get; set; }
    public string UserId { get; set; }
    public bool PaymentFailed { get; set; }
    public IDictionary<string, string> Metadata { get; set; }
}
