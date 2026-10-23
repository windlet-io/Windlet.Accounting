using Evento;

namespace Domain.Commands;

public class ConfigureLicensing : Command
{
    public string CorrelationId { get; set; }
    public IDictionary<string, string> Metadata { get; set; }
}