using Evento;

namespace Domain.Commands;

public class SetObjectKeep : Command
{
    public string TenantId { get; set; } = string.Empty;
    public string Key { get; set; } = string.Empty;
    public string Upload { get; set; } = string.Empty;
    public int? Days { get; set; }
    public DateTime? Until { get; set; }
    public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
}
