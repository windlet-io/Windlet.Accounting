using Evento;

namespace Domain.Commands;

public class SetModelName : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string Anchor { get; set; } = string.Empty;
    public string? AnchorKey { get; set; }
    public string? Name { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
