using Evento;

namespace Domain.Commands;

public class DeprecateLicense : Command
{
    public string CorrelationId { get; set; }
    public string LicenseId { get; set; }
    public IDictionary<string, string> Metadata { get; set; }
}
