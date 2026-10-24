using Evento;

namespace Domain.Commands;

public class GenerateApiKey : Command
{
    public string Hash { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    /// <summary>Optional: what the key is for, as the person named it on the account page.</summary>
    public string? Label { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}