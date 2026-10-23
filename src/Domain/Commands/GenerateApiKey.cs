using Evento;

namespace Domain.Commands;

public class GenerateApiKey : Command
{
    public string Hash { get; set; }
    public string TenantId { get; set; }
    public IDictionary<string, string> Metadata { get; set; }
}