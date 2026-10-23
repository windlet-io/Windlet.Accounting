using Evento;

namespace Domain.Commands;

public class GenerateApiKey : Command
{
    public string Hash { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}